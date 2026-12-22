using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// TRANG CHU DIEU PHOI VIEN
//
// GET /api/dispatcher/home
//   - Tong quan hom nay : yeu cau dang mo, nguoi dang den, don vi da thu,
//                         loi goi da gui (tinh tu 0 gio hom nay)
//   - Can xu ly ngay    : yeu cau sap het han (< 60 phut), chua dieu phoi
//                         dot nao, hoac co nguoi dang den cho xac nhan
//   - Kho mau tom tat   : 8 nhom, nhom duoi 5 don vi to do o ung dung
//
// GET /api/dispatcher/arrivals/by-donor/{donorId}
//   Loi tat "Quet QR" o trang chu: quet the nguoi hien -> tim loi goi
//   DANG DEN cua nguoi do tai benh vien minh -> ung dung hoi xac nhan
//   "Da hien" roi goi API confirm-donation co san.
//
// Pham vi giong RequestsController: Dispatcher chi thay benh vien minh,
// Admin khong gui hospitalId thi xem tong tat ca benh vien.
// =====================================================================

[ApiController]
[Route("api/dispatcher")]
[Authorize(Roles = "Dispatcher,Admin")]
public sealed class DispatcherHomeController : ControllerBase
{
    private readonly AppDbContext _db;

    private const int DeadlineSoonMinutes = 60;
    private const int LowStockUnits = 5;

    /// <summary>So canh bao sap thieu hien toi da o trang chu (muc 6.8).</summary>
    private const int MaxSupplyAlerts = 6;
    private const int MaxActionItems = 10;

    /// <summary>Nguoi tu huy trong khoang nay moi hien o muc "Can xu ly ngay".</summary>
    private const int RecentCancelMinutes = 60;

    private static readonly (BloodGroup Group, RhFactor Rh)[] AllGroups =
    {
        (BloodGroup.A,  RhFactor.Positive), (BloodGroup.A,  RhFactor.Negative),
        (BloodGroup.B,  RhFactor.Positive), (BloodGroup.B,  RhFactor.Negative),
        (BloodGroup.AB, RhFactor.Positive), (BloodGroup.AB, RhFactor.Negative),
        (BloodGroup.O,  RhFactor.Positive), (BloodGroup.O,  RhFactor.Negative)
    };

    public DispatcherHomeController(AppDbContext db) => _db = db;

    // -----------------------------------------------------------------
    [HttpGet("home")]
    public async Task<ActionResult<DispatcherHomeDto>> GetHome(
        [FromQuery] Guid? hospitalId, CancellationToken ct)
    {
        var scope = ResolveScope(hospitalId);
        if (scope.Error is not null) return scope.Error;
        Guid? hid = scope.HospitalId;

        var now = DateTimeOffset.Now;
        var todayStart = new DateTimeOffset(now.Date, now.Offset);

        // --- Yeu cau dang mo ---
        var requestQuery = _db.BloodRequests.Where(r => r.Status == RequestStatus.Open);
        if (hid is { } h1) requestQuery = requestQuery.Where(r => r.HospitalId == h1);

        var open = await requestQuery
            .Select(r => new
            {
                r.Id,
                r.BloodGroup,
                r.RhFactor,
                r.Component,
                r.Priority,
                r.UnitsNeeded,
                r.UnitsFulfilled,
                r.Deadline
            })
            .ToListAsync(ct);

        var openIds = open.Select(r => r.Id).ToList();

        // Yeu cau da co it nhat mot dot goi
        var dispatched = (await _db.CallRounds
                .Where(cr => openIds.Contains(cr.BloodRequestId))
                .Select(cr => cr.BloodRequestId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        // Nguoi da nhan loi, dang den - theo tung yeu cau
        var awaiting = await _db.Calls
            .Where(c => c.ResponseStatus == CallResponseStatus.Accepted
                     && openIds.Contains(c.CallRound.BloodRequestId))
            .GroupBy(c => c.CallRound.BloodRequestId)
            .Select(g => new { RequestId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RequestId, x => x.Count, ct);

        // Nguoi vua tu huy (60 phut qua) - theo tung yeu cau. Chi bao khi
        // yeu cau van con thieu nguoi (xem actionItems ben duoi): da du
        // nguoi dang den thi viec ai do huy khong can xu ly gi them.
        var cancelSince = now.AddMinutes(-RecentCancelMinutes);
        var cancelled = await _db.Calls
            .Where(c => c.ResponseStatus == CallResponseStatus.CancelledByDonor
                     && c.CancelledAt >= cancelSince
                     && openIds.Contains(c.CallRound.BloodRequestId))
            .GroupBy(c => c.CallRound.BloodRequestId)
            .Select(g => new { RequestId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RequestId, x => x.Count, ct);

        // --- Thong ke hom nay ---
        var callsToday = _db.Calls.Where(c => c.SentAt >= todayStart);
        if (hid is { } h2) callsToday = callsToday.Where(c => c.CallRound.BloodRequest.HospitalId == h2);

        var donationsToday = _db.Donations.Where(d => d.DonatedAt >= todayStart);
        if (hid is { } h3) donationsToday = donationsToday.Where(d => d.HospitalId == h3);

        var stats = new DispatcherStatsDto
        {
            OpenRequests = open.Count,
            DonorsOnTheWay = awaiting.Values.Sum(),
            UnitsCollectedToday = await donationsToday.CountAsync(ct),
            CallsSentToday = await callsToday.CountAsync(ct)
        };

        // --- Can xu ly ngay ---
        var actionItems = open
            .Select(r =>
            {
                int minutes = Math.Max(0, (int)(r.Deadline - now).TotalMinutes);
                int onTheWay = awaiting.GetValueOrDefault(r.Id);
                bool stillShort = r.UnitsNeeded - r.UnitsFulfilled - onTheWay > 0;
                return new ActionItemDto
                {
                    RequestId = r.Id,
                    BloodGroupText = FormatGroup(r.BloodGroup, r.RhFactor),
                    Component = r.Component,
                    ComponentText = ComponentInfo.Text(r.Component),
                    Priority = r.Priority.ToString(),
                    UnitsRemaining = Math.Max(0, r.UnitsNeeded - r.UnitsFulfilled),
                    Deadline = r.Deadline,
                    MinutesRemaining = minutes,
                    DeadlineSoon = minutes < DeadlineSoonMinutes,
                    NotDispatched = !dispatched.Contains(r.Id),
                    AwaitingConfirmation = onTheWay,
                    RecentCancellations = stillShort ? cancelled.GetValueOrDefault(r.Id) : 0
                };
            })
            .Where(a => a.DeadlineSoon || a.NotDispatched || a.AwaitingConfirmation > 0
                     || a.RecentCancellations > 0)
            .OrderBy(a => a.Deadline)
            .Take(MaxActionItems)
            .ToList();

        // --- Kho mau (chi khi xem mot benh vien) ---
        string hospitalName = "Tat ca benh vien";
        var inventory = new List<InventoryItemDto>();
        var supplyAlerts = new List<SupplyAlertDto>();
        bool forecastReady = false;

        if (hid is { } h4)
        {
            hospitalName = await _db.Hospitals
                .Where(x => x.Id == h4)
                .Select(x => x.Name)
                .FirstOrDefaultAsync(ct) ?? string.Empty;

            // Muc 6.4: tong cac lo co hong cau (mau toan phan + khoi hong cau)
            // con dung duoc - lo qua han khong tinh.
            var stock = await InventoryStore.RedCellStockAsync(
                _db, new[] { h4 }, DateOnly.FromDateTime(now.Date), ct);

            inventory = AllGroups.Select(g =>
            {
                stock.TryGetValue((h4, g.Group, g.Rh), out var row);
                return new InventoryItemDto
                {
                    BloodGroup = g.Group,
                    RhFactor = g.Rh,
                    BloodGroupText = FormatGroup(g.Group, g.Rh),
                    UnitsAvailable = row?.Units ?? 0,
                    UpdatedAt = row?.UpdatedAt
                };
            }).ToList();

            // Muc 6.8: canh bao sap thieu - sap thieu truoc, it ngay truoc.
            var forecast = await SupplyForecaster.LoadAsync(_db, h4, now, ct);
            forecastReady = forecast.EnoughHistory;
            supplyAlerts = forecast.Items
                .Where(kv => kv.Value.Status is SupplyForecaster.Status.Shortage or SupplyForecaster.Status.Watch
                          && kv.Value.DaysOfSupply is not null)
                .OrderBy(kv => kv.Value.Status == SupplyForecaster.Status.Shortage ? 0 : 1)
                .ThenBy(kv => kv.Value.DaysOfSupply)
                .ThenBy(kv => kv.Key.Component)
                .Take(MaxSupplyAlerts)
                .Select(kv => new SupplyAlertDto
                {
                    BloodGroupText = FormatGroup(kv.Key.Group, kv.Key.Rh),
                    Component = kv.Key.Component,
                    ComponentText = ComponentInfo.Text(kv.Key.Component),
                    UnitsAvailable = kv.Value.UnitsAvailable,
                    AvgDailyUse = kv.Value.AvgDailyUse,
                    DaysOfSupply = kv.Value.DaysOfSupply!.Value,
                    Status = kv.Value.Status.ToString()
                })
                .ToList();
        }

        // Tinh nang C: dang ky hien dang cho xac nhan / da hen chua xong.
        var nowOffers = DateTimeOffset.Now;
        var offerRows = await _db.DonationOffers
            .Where(o => (hid == null || o.HospitalId == hid)
                     && (o.Status == OfferStatus.Pending || o.Status == OfferStatus.Accepted))
            .Select(o => new { o.Status, o.WindowEnd })
            .ToListAsync(ct);

        return Ok(new DispatcherHomeDto
        {
            PendingOffers = offerRows.Count(o =>
                OfferRules.Effective(o.Status, o.WindowEnd, nowOffers) == OfferStatus.Pending),
            UpcomingOffers = offerRows.Count(o =>
                o.Status == OfferStatus.Accepted && OfferRules.IsActive(o.Status, o.WindowEnd, nowOffers)),
            HospitalId = hid,
            HospitalName = hospitalName,
            Stats = stats,
            ActionItems = actionItems,
            Inventory = inventory,
            LowStockUnits = LowStockUnits,
            SupplyAlerts = supplyAlerts,
            SupplyForecastReady = forecastReady
        });
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Tim loi goi DANG DEN cua nguoi hien (quet tu ma QR) tai benh vien
    /// minh. Chi tra thong tin - viec xac nhan "Da hien" van di qua API
    /// confirm-donation nhu khi bam nut, de khong co hai duong ghi du lieu.
    /// </summary>
    [HttpGet("arrivals/by-donor/{donorId:guid}")]
    public async Task<ActionResult<ArrivalLookupDto>> FindArrival(
        Guid donorId, [FromQuery] Guid? hospitalId, CancellationToken ct)
    {
        var scope = ResolveScope(hospitalId);
        if (scope.Error is not null) return scope.Error;
        Guid? hid = scope.HospitalId;

        var query = _db.Calls.Where(c =>
            c.DonorId == donorId
            && c.ResponseStatus == CallResponseStatus.Accepted
            && c.CallRound.BloodRequest.Status == RequestStatus.Open);

        if (hid is { } h) query = query.Where(c => c.CallRound.BloodRequest.HospitalId == h);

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

        if (hit is null)
            return NotFound(new
            {
                message = "Nguoi hien nay khong co loi goi dang den nao tai benh vien cua ban."
            });

        // Lay tu Donors truoc, ten tu Users sau (left join): thieu tai khoan
        // thi van co nhom mau va ngay hien gan nhat cho nhan vien kham.
        var donor = await _db.Donors
            .Where(d => d.Id == donorId)
            .Select(d => new
            {
                FullName = _db.Users.Where(u => u.Id == d.UserId).Select(u => u.FullName).FirstOrDefault(),
                d.BloodGroup,
                d.RhFactor,
                d.LastDonationDate,
                GroupVerified = d.BloodGroupVerifiedAt != null
            })
            .FirstOrDefaultAsync(ct);

        int donationCount = await _db.Donations.CountAsync(x => x.DonorId == donorId, ct);

        return Ok(new ArrivalLookupDto
        {
            RequestId = hit.RequestId,
            CallId = hit.CallId,
            DonorName = donor?.FullName ?? "ND-" + donorId.ToString()[..8].ToUpperInvariant(),
            DonorBloodGroupText = donor is null ? string.Empty : FormatGroup(donor.BloodGroup, donor.RhFactor),
            DonorBloodGroupVerified = donor?.GroupVerified ?? false,
            RequestBloodGroupText = FormatGroup(hit.BloodGroup, hit.RhFactor),
            UnitsRemaining = Math.Max(0, hit.UnitsNeeded - hit.UnitsFulfilled),
            ExpectedArrivalAt = ArrivalPrepService.ExpectedArrival(hit.EtaAt, hit.RespondedAt, hit.TravelTimeMinutes),
            EtaReportedByDonor = hit.EtaAt is not null,
            DonationCount = donationCount,
            LastDonationDate = donor?.LastDonationDate,
            PreScreening = hit.Pre is null
                ? null
                : ArrivalPrepService.ToStaffView(hit.Pre.AnswersJson, hit.Pre.Flagged, hit.Pre.SubmittedAt)
        });
    }

    // =================================================================
    // Ho tro
    // =================================================================

    /// <summary>
    /// Dispatcher: benh vien minh (bat buoc). Admin: hospitalId neu co,
    /// khong co thi null = tat ca benh vien.
    /// </summary>
    private (Guid? HospitalId, ActionResult? Error) ResolveScope(Guid? requested)
    {
        if (User.IsInRole("Admin")) return (requested, null);

        var claim = User.FindFirst("hospitalId")?.Value;
        if (Guid.TryParse(claim, out var mine)) return (mine, null);

        return (null, StatusCode(StatusCodes.Status403Forbidden, new
        {
            message = "Tai khoan dieu phoi vien nay chua duoc gan benh vien. "
                    + "Lien he quan tri vien de duoc phan cong."
        }));
    }

    private static string FormatGroup(BloodGroup g, RhFactor rh)
        => g + (rh == RhFactor.Positive ? "+" : "-");
}