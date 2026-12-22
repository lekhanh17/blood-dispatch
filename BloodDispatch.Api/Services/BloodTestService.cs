using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// TINH NANG B - GHI KET QUA XET NGHIEM NHOM MAU CUA MOT LAN HIEN
//
// Moi don vi mau deu duoc phong xet nghiem dinh nhom ABO/Rh truoc khi su
// dung. Dieu phoi vien cua BENH VIEN NOI HIEN ghi ket qua do vao he thong:
//   - Nhom mau cua nguoi hien chuyen tu "tu khai" sang "da xac minh" (bo
//     giai tin tuong hon: g_i = 1).
//   - Khac voi khai bao: sua ho so nguoi hien theo xet nghiem.
//   - Khong dung duoc cho benh nhan cua yeu cau: tru don vi khoi so da du,
//     yeu cau da dong vi "du mau" duoc mo lai de goi them nguoi.
//
// Khong lo nguoi hien dang co loi goi khac bi sai nhom sau khi sua: don vi
// duoc xet nghiem la lan hien vua roi, nguoi hien dang trong gian cach
// 84 ngay nen bo giai khong goi ho, va muc 6.1 khong cho mot nguoi co hai
// loi goi chong nhau.
// =====================================================================

public sealed class BloodTestService
{
    private readonly AppDbContext _db;

    public BloodTestService(AppDbContext db) => _db = db;

    /// <param name="hospitalScope">
    /// Benh vien cua dieu phoi vien. Null = quan tri vien (moi benh vien).
    /// Don vi hien o benh vien khac -> KeyNotFoundException (404), khong
    /// de lo don vi nao ton tai.
    /// </param>
    public async Task<BloodTestResultDto> RecordAsync(
        Guid donationId,
        BloodGroup group,
        RhFactor rh,
        Guid? hospitalScope,
        Guid? userId,
        CancellationToken ct = default)
    {
        if (!Enum.IsDefined(group) || !Enum.IsDefined(rh))
            throw new ArgumentException("Nhom mau khong hop le.");

        var donation = await _db.Donations
            .Include(d => d.Donor)
            .Include(d => d.BloodRequest)
            .FirstOrDefaultAsync(d => d.Id == donationId, ct);

        if (donation is null || (hospitalScope is { } mine && donation.HospitalId != mine))
            throw new KeyNotFoundException($"Khong tim thay lan hien {donationId}");

        // Ghi mot lan: sua lai ket qua se lam lech so don vi da tru / da cong.
        if (donation.TestedAt is not null)
            throw new InvalidOperationException("Don vi mau nay da ghi ket qua xet nghiem.");

        var now = DateTimeOffset.Now;
        var donor = donation.Donor;

        var declaredGroup = donor.BloodGroup;
        var declaredRh = donor.RhFactor;
        bool matched = declaredGroup == group && declaredRh == rh;

        donation.DeclaredBloodGroup = declaredGroup;
        donation.DeclaredRhFactor = declaredRh;
        donation.TestedBloodGroup = group;
        donation.TestedRhFactor = rh;
        donation.TestedAt = now;
        donation.TestedByUserId = userId;

        // Xet nghiem la su that: ho so nguoi hien theo xet nghiem.
        donor.BloodGroup = group;
        donor.RhFactor = rh;
        donor.BloodGroupVerifiedAt = now;
        donor.BloodGroupVerifiedHospitalId = donation.HospitalId;
        donor.UpdatedAt = now;

        bool excluded = false, reopened = false;
        var request = donation.BloodRequest;

        if (request is not null
            && !BloodComponents.CanReceive(request.Component, request.BloodGroup, request.RhFactor, group, rh))
        {
            // Don vi da duoc tinh vao yeu cau luc xac nhan "Da hien" nhung
            // khong truyen duoc cho benh nhan nay: tru ra cho so lieu dung.
            excluded = true;
            donation.ExcludedFromRequest = true;
            request.UnitsFulfilled = Math.Max(0, request.UnitsFulfilled - 1);

            if (request.Status == RequestStatus.Fulfilled && request.UnitsFulfilled < request.UnitsNeeded)
            {
                if (request.Deadline > now)
                {
                    // Con han: mo lai de dieu phoi vien goi dot tiep theo.
                    request.Status = RequestStatus.Open;
                    request.ClosedAt = null;
                    reopened = true;
                }
                else
                {
                    // Qua han chot ma thuc te chua du mau: giong cach
                    // ExpiryCleanupService danh dau yeu cau qua han.
                    request.Status = RequestStatus.Failed;
                    request.ClosedAt = now;
                }
            }
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (DbWriteConflicts.IsWriteConflict(e))
        {
            throw new InvalidOperationException(
                "Du lieu cua don vi / yeu cau nay vua duoc ghi o may khac, hay tai lai man hinh roi thu lai.");
        }

        string tested = Format(group, rh);
        string declared = Format(declaredGroup, declaredRh);

        string message = matched
            ? $"Da xac minh nhom mau {tested}."
            : $"Nhom mau xet nghiem {tested} khac voi khai bao {declared}: da cap nhat ho so nguoi hien.";

        if (excluded)
        {
            message += $" Don vi nay khong dung duoc cho yeu cau {Format(request!.BloodGroup, request.RhFactor)}"
                     + ", da tru 1 don vi"
                     + (reopened ? " va mo lai yeu cau de goi them nguoi." : ".");
        }

        return new BloodTestResultDto
        {
            DonationId = donation.Id,
            DeclaredBloodGroupText = declared,
            TestedBloodGroupText = tested,
            Matched = matched,
            ExcludedFromRequest = excluded,
            RequestReopened = reopened,
            RequestStatus = request?.Status.ToString(),
            UnitsFulfilled = request?.UnitsFulfilled,
            UnitsNeeded = request?.UnitsNeeded,
            Message = message
        };
    }

    public static string Format(BloodGroup g, RhFactor rh) => g + (rh == RhFactor.Positive ? "+" : "-");
}
