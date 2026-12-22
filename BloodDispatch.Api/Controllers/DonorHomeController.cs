using System.Security.Claims;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// TRANG CHU NGUOI HIEN
//
// GET /api/donors/me/home - mot loi goi tra du bon phan:
//   1. The hien mau  : ma QR de dieu phoi vien quet khi xac nhan "Da hien"
//   2. Dang thieu mau: benh vien trong ban kinh 30 km dang thieu nhom mau
//                      ma NGUOI NAY CHO DUOC (ton kho thap hoac co yeu cau
//                      dang mo). Lay tu kho mau dieu phoi vien nhap.
//   3. Thanh tich    : so lan hien, tong ml, so ca da giup
//   4. Tuong thich   : cho duoc ai, nhan duoc tu ai - dung CHUNG bang
//                      tuong thich voi bo giai (BloodCompatibility)
//
// Khoang cach tinh trong SQL Server (kieu geography -> met). KHONG tinh
// trong bo nho: NetTopologySuite trong bo nho tra ve DO, khong phai met.
// =====================================================================

[ApiController]
[Route("api/donors/me/home")]
[Authorize]
public sealed class DonorHomeController : ControllerBase
{
    private readonly AppDbContext _db;

    /// <summary>Ban kinh tim benh vien dang thieu mau.</summary>
    private const double ShortageRadiusMeters = 30_000;

    /// <summary>Ton kho duoi muc nay thi coi la thieu.</summary>
    private const int LowStockUnits = 5;

    /// <summary>So dong "dang thieu mau" toi da tra ve.</summary>
    private const int MaxShortages = 5;

    private static readonly (BloodGroup Group, RhFactor Rh)[] AllGroups =
    {
        (BloodGroup.A,  RhFactor.Positive), (BloodGroup.A,  RhFactor.Negative),
        (BloodGroup.B,  RhFactor.Positive), (BloodGroup.B,  RhFactor.Negative),
        (BloodGroup.AB, RhFactor.Positive), (BloodGroup.AB, RhFactor.Negative),
        (BloodGroup.O,  RhFactor.Positive), (BloodGroup.O,  RhFactor.Negative)
    };

    private readonly QrTokenService? _qr;

    public DonorHomeController(AppDbContext db, QrTokenService? qr = null)
    {
        _db = db;
        _qr = qr;
    }

    /// <summary>
    /// Tinh nang D: ma QR ky so, het han sau vai phut. The nguoi hien goi lai
    /// truoc khi het han de doi ma - anh chup man hinh cu khong dung duoc.
    /// </summary>
    [HttpGet("/api/donors/me/qr")]
    public async Task<ActionResult<DonorQrDto>> GetQr(CancellationToken ct)
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(claim, out var userId)) return Unauthorized();
        if (_qr is null) return StatusCode(StatusCodes.Status503ServiceUnavailable);

        var donorId = await _db.Donors.Where(d => d.UserId == userId).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tai khoan nay chua co ho so nguoi hien." });

        var (token, expires) = _qr.Issue(donorId.Value, DateTimeOffset.Now);
        return Ok(new DonorQrDto
        {
            Payload = token, ExpiresAt = expires, ExpiresInSeconds = SecondsLeft(expires)
        });
    }

    private static int SecondsLeft(DateTimeOffset expires) =>
        Math.Max(0, (int)(expires - DateTimeOffset.Now).TotalSeconds);

    [HttpGet]
    public async Task<ActionResult<DonorHomeDto>> Get(CancellationToken ct)
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(claim, out var userId)) return Unauthorized();

        var donor = await _db.Donors
            .Where(d => d.UserId == userId)
            .Select(d => new { d.Id, d.BloodGroup, d.RhFactor, d.Location, d.DeferredUntil })
            .FirstOrDefaultAsync(ct);

        if (donor is null)
            return NotFound(new { message = "Tai khoan nay chua co ho so nguoi hien." });

        // -------------------------------------------------------------
        // 4. Tuong thich nhom mau
        // -------------------------------------------------------------
        var canDonateTo = AllGroups
            .Where(g => BloodCompatibility.CanReceive(g.Group, g.Rh, donor.BloodGroup, donor.RhFactor))
            .ToList();

        var compatibility = new BloodCompatibilityDto
        {
            BloodGroupText = FormatGroup(donor.BloodGroup, donor.RhFactor),
            CanDonateTo = canDonateTo.Select(g => FormatGroup(g.Group, g.Rh)).ToList(),
            CanReceiveFrom = AllGroups
                .Where(g => BloodCompatibility.CanReceive(donor.BloodGroup, donor.RhFactor, g.Group, g.Rh))
                .Select(g => FormatGroup(g.Group, g.Rh))
                .ToList()
        };

        // -------------------------------------------------------------
        // 3. Thanh tich
        // -------------------------------------------------------------
        var donations = await (from dn in _db.Donations
                               join h in _db.Hospitals on dn.HospitalId equals h.Id
                               where dn.DonorId == donor.Id
                               orderby dn.DonatedAt descending
                               select new
                               {
                                   dn.DonatedAt,
                                   dn.VolumeMl,
                                   dn.BloodRequestId,
                                   HospitalName = h.Name
                               })
                              .ToListAsync(ct);

        var achievements = new DonorAchievementDto
        {
            TotalDonations = donations.Count,
            TotalVolumeMl = donations.Sum(d => (int)d.VolumeMl),
            RequestsHelped = donations
                .Select(d => (Guid?)d.BloodRequestId)
                .Where(id => id is not null)
                .Distinct()
                .Count(),
            FirstDonationAt = donations.Count == 0 ? null : donations[^1].DonatedAt,
            LastDonationAt = donations.Count == 0 ? null : donations[0].DonatedAt,
            LastHospitalName = donations.Count == 0 ? null : donations[0].HospitalName
        };

        // -------------------------------------------------------------
        // 2. Benh vien gan day dang thieu nhom mau minh cho duoc
        // -------------------------------------------------------------
        var shortages = new List<HospitalShortageDto>();

        if (donor.Location is not null && canDonateTo.Count > 0)
        {
            var hospitals = await _db.Hospitals
                .Where(h => h.Location.Distance(donor.Location) <= ShortageRadiusMeters)
                .Select(h => new
                {
                    h.Id,
                    h.Name,
                    Meters = h.Location.Distance(donor.Location),
                    // Doc X / Y trong bo nho. Kieu geography: X = kinh do, Y = vi do.
                    Point = h.Location
                })
                .ToListAsync(ct);

            var hospitalIds = hospitals.Select(h => h.Id).ToList();

            // Muc 6.4: ton co hong cau con dung duoc (bo lo qua han).
            var stock = await InventoryStore.RedCellStockAsync(
                _db, hospitalIds, DateOnly.FromDateTime(DateTime.Today), ct);

            var openRequests = await _db.BloodRequests
                .Where(r => r.Status == RequestStatus.Open && hospitalIds.Contains(r.HospitalId))
                .Select(r => new { r.HospitalId, r.BloodGroup, r.RhFactor, r.Priority })
                .ToListAsync(ct);

            foreach (var h in hospitals)
            {
                foreach (var g in canDonateTo)
                {
                    stock.TryGetValue((h.Id, g.Group, g.Rh), out var row);

                    var requests = openRequests
                        .Where(r => r.HospitalId == h.Id && r.BloodGroup == g.Group && r.RhFactor == g.Rh)
                        .ToList();

                    // Benh vien chua nhap so lieu nhom nay va khong co yeu cau
                    // dang mo -> khong biet co thieu hay khong, bo qua.
                    bool lowStock = row is not null && row.Units < LowStockUnits;
                    if (!lowStock && requests.Count == 0) continue;

                    shortages.Add(new HospitalShortageDto
                    {
                        HospitalId = h.Id,
                        HospitalName = h.Name,
                        DistanceKm = Math.Round(h.Meters / 1000.0, 1),
                        Latitude = h.Point.Y,
                        Longitude = h.Point.X,
                        BloodGroupText = FormatGroup(g.Group, g.Rh),
                        UnitsAvailable = row?.Units,
                        OpenRequests = requests.Count,
                        Urgent = requests.Any(r => r.Priority is RequestPriority.Urgent or RequestPriority.Critical)
                    });
                }
            }

            // Gap truoc, nhieu yeu cau truoc, it ton kho truoc, gan truoc
            shortages = shortages
                .OrderByDescending(s => s.Urgent)
                .ThenByDescending(s => s.OpenRequests)
                .ThenBy(s => s.UnitsAvailable ?? int.MaxValue)
                .ThenBy(s => s.DistanceKm)
                .Take(MaxShortages)
                .ToList();
        }

        // Tinh nang D: ma ky so co han thay cho ma co dinh "BLOODDISPATCH:DONOR:<id>".
        var qr = _qr?.Issue(donor.Id, DateTimeOffset.Now) ?? (Token: string.Empty, ExpiresAt: DateTimeOffset.Now);

        return Ok(new DonorHomeDto
        {
            DonorId = donor.Id,
            QrPayload = qr.Token,
            QrExpiresAt = qr.ExpiresAt,
            QrExpiresInSeconds = SecondsLeft(qr.ExpiresAt),
            DeferredUntil = donor.DeferredUntil is { } until && until > DateTimeOffset.Now ? until : null,
            Achievements = achievements,
            Compatibility = compatibility,
            Shortages = shortages,
            ShortageRadiusKm = ShortageRadiusMeters / 1000
        });
    }

    private static string FormatGroup(BloodGroup g, RhFactor rh)
        => g + (rh == RhFactor.Positive ? "+" : "-");
}