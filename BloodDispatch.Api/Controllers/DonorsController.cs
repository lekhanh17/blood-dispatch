using System.Security.Claims;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// MAN HINH HO SO CUA NGUOI HIEN
//
// Moi endpoint o day deu lam viec voi "nguoi dang dang nhap", danh tinh
// doc tu claim trong token chu KHONG nhan qua duong dan URL.
//
// Day la khac biet an ninh quan trong: neu de /api/donors/{id} thi bat ky
// ai cung xem duoc ho so y te cua bat ky ai chi can doan dung ma. Lo hong
// do goi la IDOR - Insecure Direct Object Reference.
// =====================================================================

[ApiController]
[Route("api/donors")]
[Authorize]
public sealed class DonorsController : ControllerBase
{
    private readonly AppDbContext _db;

    /// <summary>
    /// Gian cach mac dinh cua bo giai (84 ngay sau mau toan phan, 14 ngay
    /// sau gan tach - TT26 Dieu 6). Dung chung mot nguon voi bo giai de ngay
    /// "duoc hien lai" tren ung dung khop voi viec co duoc goi hay khong.
    /// </summary>
    private static readonly SolverOptions GapRules = new();

    public DonorsController(AppDbContext db) => _db = db;

    // -----------------------------------------------------------------
    /// <summary>
    /// Ho so cua chinh nguoi dang dang nhap.
    /// Latitude / Longitude: toa do nha, ung dung CHI dung lam diem xuat
    /// phat khi ve duong di (nut "Chi duong"). Kieu geography luu
    /// Point(X = kinh do, Y = vi do).
    /// </summary>
    [HttpGet("me")]
    public async Task<ActionResult<DonorProfileDto>> GetMe(CancellationToken ct)
    {
        var userId = GetUserId();

        var donor = await _db.Donors.FirstOrDefaultAsync(d => d.UserId == userId, ct);
        if (donor is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        var today = DateOnly.FromDateTime(DateTime.Today);
        var since = DateTimeOffset.Now.AddDays(-30);

        int totalDonations = await _db.Donations.CountAsync(x => x.DonorId == donor.Id, ct);
        int recentCalls = await _db.Calls.CountAsync(
            c => c.DonorId == donor.Id && c.SentAt >= since, ct);

        DateOnly? nextEligible = donor.LastDonationDate is { } last
            ? last.AddDays(BloodComponents.MinGapDays(donor.LastDonationComponent, GapRules))
            : null;

        int age = today.Year - donor.DateOfBirth.Year;
        if (donor.DateOfBirth.AddYears(age) > today) age--;

        // Tinh nang B: noi xac minh + nhom mau da khai neu xet nghiem khac.
        string? verifiedBy = donor.BloodGroupVerifiedHospitalId is { } vh
            ? await _db.Hospitals.Where(h => h.Id == vh).Select(h => h.Name).FirstOrDefaultAsync(ct)
            : null;
        var lastTest = await _db.Donations
            .Where(x => x.DonorId == donor.Id && x.TestedAt != null)
            .OrderByDescending(x => x.TestedAt)
            .Select(x => new { x.DeclaredBloodGroup, x.DeclaredRhFactor, x.TestedBloodGroup, x.TestedRhFactor })
            .FirstOrDefaultAsync(ct);
        string? declaredDiffers =
            lastTest is { DeclaredBloodGroup: { } dg, DeclaredRhFactor: { } dr }
            && (dg != lastTest.TestedBloodGroup || dr != lastTest.TestedRhFactor)
                ? BloodTestService.Format(dg, dr)
                : null;

        return Ok(new DonorProfileDto
        {
            DonorId = donor.Id,
            FullName = User.FindFirst("fullName")?.Value ?? string.Empty,
            BloodGroupText = donor.BloodGroup
                + (donor.RhFactor == Domain.Enums.RhFactor.Positive ? "+" : "-"),
            Age = age,
            WeightKg = donor.WeightKg,
            AddressText = donor.AddressText,
            IsAvailable = donor.IsAvailable,
            HealthEligible = donor.HealthEligible,
            LastDonationDate = donor.LastDonationDate,
            TotalDonations = totalDonations,
            NextEligibleDate = nextEligible,
            EligibleNow = nextEligible is null || nextEligible <= today,
            CallsReceivedLast30Days = recentCalls,
            Latitude = donor.Location?.Y,
            Longitude = donor.Location?.X,
            AllowDirectContact = donor.DirectContactConsentAt is not null,
            DirectContactConsentAt = donor.DirectContactConsentAt,
            BloodGroupVerified = donor.BloodGroupVerifiedAt is not null,
            BloodGroupVerifiedAt = donor.BloodGroupVerifiedAt,
            BloodGroupVerifiedHospitalName = verifiedBy,
            DeclaredBloodGroupText = declaredDiffers
        });
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Bat / tat dong y cho benh vien goi dien, nhan SMS, Zalo truc tiep khi
    /// chua tra loi loi goi. Tat co hieu luc ngay: man dieu phoi vien thoi
    /// cho lien he voi cac loi goi dang cho cua nguoi nay.
    /// </summary>
    [HttpPut("me/direct-contact")]
    public async Task<IActionResult> SetDirectContact(
        [FromBody] DirectContactConsentDto dto, CancellationToken ct)
    {
        var userId = GetUserId();

        var donor = await _db.Donors.FirstOrDefaultAsync(d => d.UserId == userId, ct);
        if (donor is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        // Bat lai khi dang bat: giu nguyen thoi diem dong y ban dau.
        if (dto.Allow && donor.DirectContactConsentAt is null)
            donor.DirectContactConsentAt = DateTimeOffset.Now;
        else if (!dto.Allow)
            donor.DirectContactConsentAt = null;

        donor.UpdatedAt = DateTimeOffset.Now;
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            allowDirectContact = donor.DirectContactConsentAt is not null,
            directContactConsentAt = donor.DirectContactConsentAt,
            message = donor.DirectContactConsentAt is not null
                ? "Bệnh viện có thể gọi, nhắn SMS hoặc Zalo khi bạn chưa trả lời lời gọi."
                : "Bệnh viện chỉ liên hệ bạn qua thông báo trong app."
        });
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Bat tat trang thai san sang. Tat khong co nghia la khong bao gio
    /// duoc goi - no lam tang chi phi trong ham muc tieu, nen thuat toan
    /// chi goi khi khong con lua chon nao khac.
    /// </summary>
    [HttpPut("me/availability")]
    public async Task<IActionResult> SetAvailability(
        [FromBody] AvailabilityDto dto, CancellationToken ct)
    {
        var userId = GetUserId();

        var donor = await _db.Donors.FirstOrDefaultAsync(d => d.UserId == userId, ct);
        if (donor is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        donor.IsAvailable = dto.IsAvailable;
        donor.UpdatedAt = DateTimeOffset.Now;
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            isAvailable = donor.IsAvailable,
            message = donor.IsAvailable
                ? "Bạn đang ở trạng thái sẵn sàng nhận lời gọi."
                : "Đã tắt trạng thái sẵn sàng."
        });
    }

    // -----------------------------------------------------------------
    /// <summary>Dang ky thiet bi de nhan thong bao day. Ung dung Flutter goi khi khoi dong.</summary>
    [HttpPost("me/device")]
    public async Task<IActionResult> RegisterDevice(
        [FromBody] RegisterDeviceDto dto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dto.FcmToken) || dto.FcmToken.Length > 500
            || dto.Platform is { Length: > 20 })
            return BadRequest(new { message = "Mã thiết bị không hợp lệ." });

        var userId = GetUserId();

        var device = await _db.Devices.FirstOrDefaultAsync(
            d => d.UserId == userId && d.FcmToken == dto.FcmToken, ct);

        if (device is null)
        {
            device = new Device
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                FcmToken = dto.FcmToken,
                Platform = dto.Platform
            };
            _db.Devices.Add(device);
        }

        device.LastSeenAt = DateTimeOffset.Now;
        await _db.SaveChangesAsync(ct);

        return Ok(new { message = "Đã đăng ký thiết bị." });
    }

    // -----------------------------------------------------------------
    private Guid GetUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id)
            ? id
            : throw new UnauthorizedAccessException("Token không chứa danh tính hợp lệ.");
    }
}