using System.Collections.Concurrent;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// TINH NANG D - QUET QR TAI BENH VIEN
//
// Mot lan quet, ba truong hop:
//   Arrival : nguoi hien dang toi theo loi goi khan cua benh vien nay ->
//             man tiep nhan cu (phieu khai truoc, Da hien qua loi goi).
//   Offer   : nguoi hien co lich hen da nhan tai day (tinh nang C) ->
//             xac nhan Da hien theo lich hen.
//   WalkIn  : nguoi tu den -> ho so toi thieu (tuoi, can nang, nhom mau,
//             lan hien gan nhat, du dieu kien chua) -> ghi nhan lan hien.
//
// Ghi nhan nguoi tu den PHAI gui lai chinh ma QR (con han): lan hien chi
// duoc tao khi nguoi hien dang dung truoc mat, khong tao tu ma nguoi hien
// do doan / chep duoc.
// =====================================================================

/// <summary>Kiem tra + ghi mot lan hien mau toan phan (dung chung cho lich hen va nguoi tu den).</summary>
public static class WholeBloodDonation
{
    /// <summary>
    /// Yeu cau mau ma don vi nay duoc tinh vao. Null = khong tinh. Nem
    /// ArgumentException (400) neu khong phu hop, InvalidOperationException
    /// (409) neu yeu cau da dong / da du.
    /// </summary>
    public static async Task<BloodRequest?> LoadTargetAsync(
        AppDbContext db, Guid? requestId, Guid hospitalId, Donor donor, CancellationToken ct)
    {
        if (requestId is not { } rid) return null;

        var request = await db.BloodRequests.FirstOrDefaultAsync(r => r.Id == rid, ct);
        if (request is null || request.HospitalId != hospitalId)
            throw new ArgumentException("Yêu cầu máu không thuộc bệnh viện này.");
        if (request.Status != RequestStatus.Open || request.UnitsFulfilled >= request.UnitsNeeded)
            throw new InvalidOperationException("Yêu cầu này đã đóng hoặc đã đủ máu.");
        // Lan hien ngoai loi goi la mau toan phan: chi tinh cho yeu cau mau toan phan.
        if (request.Component != BloodComponent.WholeBlood
            || !BloodComponents.CanReceive(request.Component, request.BloodGroup, request.RhFactor,
                                           donor.BloodGroup, donor.RhFactor))
            throw new ArgumentException("Nhóm máu / chế phẩm không phù hợp với yêu cầu này.");
        return request;
    }

    /// <summary>Tao Donation, cap nhat gian cach nguoi hien, cong vao yeu cau (neu co). Chua luu.</summary>
    public static Donation Record(AppDbContext db, Donor donor, Guid hospitalId, BloodRequest? request, DateTimeOffset now)
    {
        var donation = new Donation
        {
            Id = Guid.NewGuid(),
            DonorId = donor.Id,
            HospitalId = hospitalId,
            BloodRequestId = request?.Id,
            DonatedAt = now,
            VolumeMl = 350,
            Component = BloodComponent.WholeBlood
        };
        db.Donations.Add(donation);

        donor.LastDonationDate = DateOnly.FromDateTime(now.LocalDateTime);
        donor.LastDonationComponent = BloodComponent.WholeBlood;
        donor.UpdatedAt = now;

        if (request is not null)
        {
            request.UnitsFulfilled++;
            if (request.UnitsFulfilled >= request.UnitsNeeded)
            {
                // Loi goi con cho cua yeu cau duoc CallHousekeeping dong o lan quet ke.
                request.Status = RequestStatus.Fulfilled;
                request.ClosedAt = now;
            }
        }
        return donation;
    }

    /// <summary>Yeu cau mau toan phan dang mo cua benh vien ma nguoi hien nay cho duoc.</summary>
    public static async Task<List<OfferRequestOptionDto>> OptionsAsync(
        AppDbContext db, Guid hospitalId, BloodGroup group, RhFactor rh, CancellationToken ct)
        => (await db.BloodRequests
                .Where(r => r.HospitalId == hospitalId
                         && r.Status == RequestStatus.Open
                         && r.Component == BloodComponent.WholeBlood
                         && r.UnitsFulfilled < r.UnitsNeeded)
                .OrderBy(r => r.Deadline)
                .ToListAsync(ct))
            .Where(r => BloodComponents.CanReceive(r.Component, r.BloodGroup, r.RhFactor, group, rh))
            .Select(r => new OfferRequestOptionDto
            {
                RequestId = r.Id,
                BloodGroupText = BloodTestService.Format(r.BloodGroup, r.RhFactor),
                UnitsRemaining = r.UnitsNeeded - r.UnitsFulfilled,
                Priority = r.Priority.ToString(),
                Deadline = r.Deadline
            })
            .ToList();
}

public sealed class CheckInService
{
    // Hai lan bam "Tiep nhan" cung luc cho mot nguoi (hai may, hay bam dup):
    // khoa theo nguoi hien trong mot may chu, lan sau thay lan hien vua ghi
    // nen bi chan vi chua du gian cach.
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> DonorLocks = new();

    private readonly AppDbContext _db;
    private readonly QrTokenService _qr;

    public CheckInService(AppDbContext db, QrTokenService qr)
    {
        _db = db;
        _qr = qr;
    }

    private QrVerifyResult VerifyOrThrow(string? raw, DateTimeOffset now)
    {
        var v = _qr.Verify(raw, now);
        if (!v.Ok)
        {
            // Het han: quet lai la xong (409). Cac loi khac: ma sai (400).
            if (v.Error == QrError.Expired) throw new InvalidOperationException(v.Message);
            throw new ArgumentException(v.Message);
        }
        return v;
    }

    /// <param name="hospitalId">
    /// Null = quan tri vien khong gan benh vien: lay benh vien ma nguoi hien
    /// dang toi / co lich hen. Nguoi tu den thi khong the doan benh vien.
    /// </param>
    public async Task<ScanResultDto> ScanAsync(string? qr, Guid? hospitalId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.Now;
        var v = VerifyOrThrow(qr, now);
        var donorId = v.DonorId;

        var donor = await _db.Donors.FirstOrDefaultAsync(d => d.Id == donorId, ct)
                    ?? throw new KeyNotFoundException("Không tìm thấy người hiến của mã QR này.");

        var here = hospitalId ?? await ExpectedHospitalAsync(donorId, now, ct)
            ?? throw new ArgumentException(
                "Người hiến không có lời gọi hay lịch hẹn nào. Tài khoản quản trị không gán bệnh viện nên "
                + "không tiếp nhận người tự đến - hãy dùng tài khoản điều phối viên.");

        var arrival = await FindArrivalAsync(donorId, here, ct);
        var offer = arrival is null ? await ActiveOfferHereAsync(donorId, here, now, ct) : null;

        return new ScanResultDto
        {
            Kind = arrival is not null ? "Arrival" : offer is not null ? "Offer" : "WalkIn",
            Arrival = arrival,
            OfferId = offer?.Id,
            OfferScheduledAt = offer?.ScheduledAt,
            Donor = await ProfileAsync(donor, here, now, ct),
            QrExpiresAt = v.ExpiresAt
        };
    }

    public async Task<WalkInResultDto> RecordWalkInAsync(
        string? qr, Guid hospitalId, Guid? bloodRequestId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.Now;
        var donorId = VerifyOrThrow(qr, now).DonorId;

        var gate = DonorLocks.GetOrAdd(donorId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var donor = await _db.Donors.FirstOrDefaultAsync(d => d.Id == donorId, ct)
                        ?? throw new KeyNotFoundException("Không tìm thấy người hiến của mã QR này.");

            // Co loi goi / lich hen o day thi phai xac nhan theo duong do, khong
            // tao them mot lan hien song song.
            if (await FindArrivalAsync(donorId, hospitalId, ct) is not null)
                throw new InvalidOperationException("Người hiến đang tới theo lời gọi khẩn - xác nhận Đã hiến theo lời gọi.");
            if (await ActiveOfferHereAsync(donorId, hospitalId, now, ct) is not null)
                throw new InvalidOperationException("Người hiến có lịch hẹn tại đây - xác nhận Đã hiến theo lịch hẹn.");

            var problem = await ProblemAsync(donor, hospitalId, now, ct);
            if (problem is not null) throw new InvalidOperationException(problem);

            var request = await WholeBloodDonation.LoadTargetAsync(_db, bloodRequestId, hospitalId, donor, ct);
            var donation = WholeBloodDonation.Record(_db, donor, hospitalId, request, now);

            // Nguoi nhan loi nhung den khi ca da du mau: ghi nhu nguoi tu den,
            // va dong loi goi cu de ho khong con bi tinh la "dang den".
            var closedCalls = await _db.Calls
                .Where(c => c.DonorId == donorId && c.ResponseStatus == CallResponseStatus.Accepted
                         && c.CallRound.BloodRequest.Status != RequestStatus.Open)
                .ToListAsync(ct);
            foreach (var c in closedCalls) c.ResponseStatus = CallResponseStatus.RequestClosed;

            // Lich DA HEN da bi chan o tren, nen o day chi con dang ky dang cho.
            await OfferService.CloseAfterDonationAsync(_db, donor, now, ct);

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (DbWriteConflicts.IsWriteConflict(e))
            {
                throw new InvalidOperationException("Dữ liệu vừa thay đổi ở máy khác, hãy quét lại mã QR.");
            }

            return new WalkInResultDto
            {
                DonationId = donation.Id,
                CountedTowardRequest = request is not null,
                RequestStatus = request?.Status.ToString(),
                Message = request is null
                    ? "Đã ghi nhận lần hiến của người tự đến."
                    : $"Đã ghi nhận lần hiến và tính vào yêu cầu {BloodTestService.Format(request.BloodGroup, request.RhFactor)}."
            };
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Ly do khong tiep nhan duoc nguoi nay hom nay (null = duoc).</summary>
    private async Task<string?> ProblemAsync(Donor donor, Guid hospitalId, DateTimeOffset now, CancellationToken ct)
    {
        var problem = OfferService.ProfileProblem(donor, DateOnly.FromDateTime(now.LocalDateTime), now);
        if (problem is not null)
            return problem.StartsWith("Bạn ", StringComparison.Ordinal) ? "Người hiến " + problem[4..] : problem;

        bool elsewhere = await _db.Calls.AnyAsync(c =>
            c.DonorId == donor.Id
            && c.ResponseStatus == CallResponseStatus.Accepted
            && c.CallRound.BloodRequest.Status == RequestStatus.Open
            && c.CallRound.BloodRequest.HospitalId != hospitalId, ct);
        if (elsewhere) return "Người hiến đang nhận lời gọi khẩn của bệnh viện khác.";

        var otherOffers = await _db.DonationOffers
            .Where(o => o.DonorId == donor.Id && o.HospitalId != hospitalId && o.Status == OfferStatus.Accepted)
            .Select(o => new { o.Status, o.WindowEnd })
            .ToListAsync(ct);
        if (otherOffers.Any(o => OfferRules.IsActive(o.Status, o.WindowEnd, now)))
            return "Người hiến đã hẹn hiến tại bệnh viện khác - nhờ họ hủy lịch đó trong ứng dụng trước.";

        return null;
    }

    private async Task<WalkInDonorDto> ProfileAsync(Donor d, Guid hospitalId, DateTimeOffset now, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        int age = today.Year - d.DateOfBirth.Year;
        if (d.DateOfBirth.AddYears(age) > today) age--;

        var problem = await ProblemAsync(d, hospitalId, now, ct);

        return new WalkInDonorDto
        {
            DonorId = d.Id,
            Name = await _db.Users.Where(u => u.Id == d.UserId).Select(u => u.FullName).FirstOrDefaultAsync(ct)
                   ?? "ND-" + d.Id.ToString()[..8].ToUpperInvariant(),
            Age = age,
            WeightKg = d.WeightKg,
            Gender = d.Gender.ToString(),
            BloodGroupText = BloodTestService.Format(d.BloodGroup, d.RhFactor),
            BloodGroupVerified = d.BloodGroupVerifiedAt is not null,
            LastDonationDate = d.LastDonationDate,
            NextEligibleDate = OfferService.NextEligibleDate(d),
            DonationCount = await _db.Donations.CountAsync(x => x.DonorId == d.Id, ct),
            EligibleNow = problem is null,
            IneligibleReason = problem,
            CompatibleRequests = await WholeBloodDonation.OptionsAsync(_db, hospitalId, d.BloodGroup, d.RhFactor, ct)
        };
    }

    /// <summary>Benh vien nguoi hien dang toi (loi goi khan truoc, roi lich hen gan nhat). Null = khong co.</summary>
    private async Task<Guid?> ExpectedHospitalAsync(Guid donorId, DateTimeOffset now, CancellationToken ct)
    {
        var called = await _db.Calls
            .Where(c => c.DonorId == donorId && c.ResponseStatus == CallResponseStatus.Accepted
                     && c.CallRound.BloodRequest.Status == RequestStatus.Open)
            .OrderByDescending(c => c.SentAt)
            .Select(c => (Guid?)c.CallRound.BloodRequest.HospitalId)
            .FirstOrDefaultAsync(ct);
        if (called is not null) return called;

        return (await _db.DonationOffers
                .Where(o => o.DonorId == donorId && o.Status == OfferStatus.Accepted)
                .ToListAsync(ct))
            .Where(o => OfferRules.IsActive(o.Status, o.WindowEnd, now))
            .OrderBy(o => o.ScheduledAt)
            .Select(o => (Guid?)o.HospitalId)
            .FirstOrDefault();
    }

    private async Task<DonationOffer?> ActiveOfferHereAsync(Guid donorId, Guid hospitalId, DateTimeOffset now, CancellationToken ct)
        => (await _db.DonationOffers
                .Where(o => o.DonorId == donorId && o.HospitalId == hospitalId && o.Status == OfferStatus.Accepted)
                .ToListAsync(ct))
            .Where(o => OfferRules.IsActive(o.Status, o.WindowEnd, now))
            .OrderBy(o => o.ScheduledAt)
            .FirstOrDefault();

    /// <summary>
    /// Loi goi DANG DEN cua nguoi hien tai benh vien [hospitalId] (null = moi
    /// benh vien, quan tri vien). Null = khong co.
    /// </summary>
    public Task<ArrivalLookupDto?> FindArrivalAsync(Guid donorId, Guid? hospitalId, CancellationToken ct = default)
        => FindArrivalAsync(_db, donorId, hospitalId, ct);

    public static async Task<ArrivalLookupDto?> FindArrivalAsync(
        AppDbContext db, Guid donorId, Guid? hospitalId, CancellationToken ct = default)
    {
        var query = db.Calls.Where(c =>
            c.DonorId == donorId
            && c.ResponseStatus == CallResponseStatus.Accepted
            && c.CallRound.BloodRequest.Status == RequestStatus.Open);

        if (hospitalId is { } h) query = query.Where(c => c.CallRound.BloodRequest.HospitalId == h);

        var hit = await query
            .OrderByDescending(c => c.SentAt)
            .Select(c => new
            {
                CallId = c.Id,
                RequestId = c.CallRound.BloodRequestId,
                c.CallRound.BloodRequest.BloodGroup,
                c.CallRound.BloodRequest.RhFactor,
                c.CallRound.BloodRequest.UnitsNeeded,
                c.CallRound.BloodRequest.UnitsFulfilled,
                c.EtaAt,
                c.RespondedAt,
                c.TravelTimeMinutes,
                Pre = c.PreScreening == null
                    ? null
                    : new { c.PreScreening.AnswersJson, c.PreScreening.Flagged, c.PreScreening.SubmittedAt }
            })
            .FirstOrDefaultAsync(ct);

        if (hit is null) return null;

        // Lay tu Donors truoc, ten tu Users sau (left join): thieu tai khoan
        // thi van co nhom mau va ngay hien gan nhat cho nhan vien kham.
        var donor = await db.Donors
            .Where(d => d.Id == donorId)
            .Select(d => new
            {
                FullName = db.Users.Where(u => u.Id == d.UserId).Select(u => u.FullName).FirstOrDefault(),
                d.BloodGroup,
                d.RhFactor,
                d.LastDonationDate,
                GroupVerified = d.BloodGroupVerifiedAt != null
            })
            .FirstOrDefaultAsync(ct);

        int donationCount = await db.Donations.CountAsync(x => x.DonorId == donorId, ct);

        return new ArrivalLookupDto
        {
            RequestId = hit.RequestId,
            CallId = hit.CallId,
            DonorName = donor?.FullName ?? "ND-" + donorId.ToString()[..8].ToUpperInvariant(),
            DonorBloodGroupText = donor is null ? string.Empty : BloodTestService.Format(donor.BloodGroup, donor.RhFactor),
            DonorBloodGroupVerified = donor?.GroupVerified ?? false,
            RequestBloodGroupText = BloodTestService.Format(hit.BloodGroup, hit.RhFactor),
            UnitsRemaining = Math.Max(0, hit.UnitsNeeded - hit.UnitsFulfilled),
            ExpectedArrivalAt = ArrivalPrepService.ExpectedArrival(hit.EtaAt, hit.RespondedAt, hit.TravelTimeMinutes),
            EtaReportedByDonor = hit.EtaAt is not null,
            DonationCount = donationCount,
            LastDonationDate = donor?.LastDonationDate,
            PreScreening = hit.Pre is null
                ? null
                : ArrivalPrepService.ToStaffView(hit.Pre.AnswersJson, hit.Pre.Flagged, hit.Pre.SubmittedAt)
        };
    }
}
