using System.Security.Claims;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// KHO MAU CUA BENH VIEN
//
// Dieu phoi vien xem va nhap kho cua benh vien minh. DispatchService doc
// kho o BUOC 0: lay mau tu kho truoc, chi goi nguoi hien cho phan con thieu.
//
// Muc 6.4 - kho theo CHE PHAM va LO:
//   GET  api/inventory                     tong quan theo che pham, nhom, lo
//   POST api/inventory/lots                nhap lo moi (cung han -> cong don)
//   PUT  api/inventory/lots/{id}           sua so don vi mot lo (kiem ke / da phat / huy)
//   POST api/inventory/discard-expired     huy moi lo da qua han
// Moi thay doi ghi mot dong so cai (InventoryMovement).
//
// Phan quyen giong RequestsController:
//   - Dispatcher: chi xem / sua kho benh vien minh truc thuoc
//   - Admin     : xem / sua kho bat ky, phai chi ro hospitalId
//
// Chong ghi de: sua lo gui kem ExpectedUnits (so luc mo man hinh), va cot
// UnitsAvailable la concurrency token. He thong vua lay mau trong luc dang
// sua -> 409, bat tai lai - tranh "hoi sinh" mau da cap cho benh nhan.
// =====================================================================

[ApiController]
[Route("api/inventory")]
[Authorize(Roles = "Dispatcher,Admin")]
public sealed class InventoryController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<InventoryController> _logger;

    /// <summary>Thu tu hien thi co dinh cua 8 nhom mau.</summary>
    private static readonly (BloodGroup Group, RhFactor Rh)[] AllGroups =
    {
        (BloodGroup.A,  RhFactor.Positive), (BloodGroup.A,  RhFactor.Negative),
        (BloodGroup.B,  RhFactor.Positive), (BloodGroup.B,  RhFactor.Negative),
        (BloodGroup.AB, RhFactor.Positive), (BloodGroup.AB, RhFactor.Negative),
        (BloodGroup.O,  RhFactor.Positive), (BloodGroup.O,  RhFactor.Negative)
    };

    public InventoryController(AppDbContext db, ILogger<InventoryController> logger)
    {
        _db = db;
        _logger = logger;
    }

    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.Date);

    // -----------------------------------------------------------------
    /// <summary>Kho theo che pham, nhom mau va lo.</summary>
    [HttpGet]
    public async Task<ActionResult<InventoryDto>> Get(
        [FromQuery] Guid? hospitalId, CancellationToken ct)
    {
        var scope = ResolveHospital(hospitalId);
        if (scope.Error is not null) return scope.Error;

        var dto = await LoadAsync(scope.HospitalId, ct);
        return dto is null ? HospitalNotFound() : Ok(dto);
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Nhap mot lo. Khong go han dung thi dung han goi y theo che pham.
    /// Lo cung nhom / che pham / han dung da co thi cong don.
    /// </summary>
    [HttpPost("lots")]
    public async Task<ActionResult<InventoryDto>> AddLot(
        [FromBody] AddLotDto dto, CancellationToken ct)
    {
        var scope = ResolveHospital(dto.HospitalId);
        if (scope.Error is not null) return scope.Error;
        Guid hid = scope.HospitalId;

        if (!Enum.IsDefined(dto.BloodGroup) || !Enum.IsDefined(dto.RhFactor))
            return BadRequest(new { message = "Nhóm máu không hợp lệ." });
        if (!Enum.IsDefined(dto.Component))
            return BadRequest(new { message = "Chế phẩm không hợp lệ." });
        if (dto.Units is < 1 or > 500)
            return BadRequest(new { message = "Số đơn vị mỗi lần nhập phải từ 1 đến 500." });

        var now = DateTimeOffset.Now;
        var today = Today(now);
        var expiry = dto.ExpiryDate ?? ComponentInfo.DefaultExpiry(dto.Component, today);

        // Han trong qua khu: nhap nham, hoac tui da het han khong duoc nhap kho.
        if (expiry < today)
            return BadRequest(new { message = "Hạn dùng đã qua. Không nhập túi máu hết hạn vào kho." });

        // Han xa hon thoi gian bao quan toi da cua che pham: gan nhu chac
        // chan go nham nam / thang.
        if (expiry > ComponentInfo.DefaultExpiry(dto.Component, today))
            return BadRequest(new
            {
                message = $"Hạn dùng vượt quá thời gian bảo quản tối đa của chế phẩm "
                        + $"({ComponentInfo.ShelfLifeDays(dto.Component)} ngày). Kiểm tra lại ngày trên nhãn."
            });

        if (!await _db.Hospitals.AnyAsync(h => h.Id == hid, ct))
            return HospitalNotFound();

        var lot = await _db.BloodInventories.FirstOrDefaultAsync(i =>
            i.HospitalId == hid && i.BloodGroup == dto.BloodGroup && i.RhFactor == dto.RhFactor
            && i.Component == dto.Component && i.ExpiryDate == expiry, ct);

        if (lot is null)
        {
            lot = new BloodInventory
            {
                Id = Guid.NewGuid(),
                HospitalId = hid,
                BloodGroup = dto.BloodGroup,
                RhFactor = dto.RhFactor,
                Component = dto.Component,
                ExpiryDate = expiry,
                UnitsAvailable = 0
            };
            _db.BloodInventories.Add(lot);
        }

        lot.UnitsAvailable += dto.Units;
        lot.UpdatedAt = now;
        _db.InventoryMovements.Add(InventoryStore.Movement(
            lot, dto.Units, InventoryMovementReason.Received, now, null, GetCurrentUserId()));

        var conflict = await SaveAsync(ct);
        if (conflict is not null) return conflict;

        _logger.LogInformation(
            "Nguoi dung {UserId} nhap {Units} don vi {Component} {Group} han {Expiry} vao kho {HospitalId}",
            GetCurrentUserId(), dto.Units, dto.Component, FormatGroup(dto.BloodGroup, dto.RhFactor), expiry, hid);

        return Ok(await LoadAsync(hid, ct));
    }

    // -----------------------------------------------------------------
    /// <summary>Sua so don vi mot lo: kiem ke, ghi da phat, hoac huy.</summary>
    [HttpPut("lots/{id:guid}")]
    public async Task<ActionResult<InventoryDto>> AdjustLot(
        Guid id, [FromBody] AdjustLotDto dto, CancellationToken ct)
    {
        if (dto.Units is < 0 or > 9999)
            return BadRequest(new { message = "Số đơn vị phải từ 0 đến 9999." });
        if (dto.Reason is not (InventoryMovementReason.Adjusted
                            or InventoryMovementReason.Issued
                            or InventoryMovementReason.Expired))
            return BadRequest(new { message = "Lý do sửa kho không hợp lệ." });

        var lot = await _db.BloodInventories.FirstOrDefaultAsync(i => i.Id == id, ct);

        // Lo cua benh vien khac: tra 404 nhu khong ton tai, khong lo thong tin.
        if (lot is null || !CanTouch(lot.HospitalId))
            return NotFound(new { message = "Không tìm thấy lô máu này." });

        if (lot.UnitsAvailable != dto.ExpectedUnits)
            return LotChanged();

        int delta = dto.Units - lot.UnitsAvailable;

        // "Da phat" va "Huy" chi lam GIAM; tang thi phai la nhap lo / kiem ke.
        if (delta > 0 && dto.Reason != InventoryMovementReason.Adjusted)
            return BadRequest(new { message = "Muốn tăng số đơn vị hãy nhập lô mới hoặc chọn kiểm kê." });

        if (delta == 0) return Ok(await LoadAsync(lot.HospitalId, ct));

        var now = DateTimeOffset.Now;
        lot.UnitsAvailable = dto.Units;
        lot.UpdatedAt = now;
        _db.InventoryMovements.Add(InventoryStore.Movement(
            lot, delta, dto.Reason, now, null, GetCurrentUserId()));

        var conflict = await SaveAsync(ct);
        if (conflict is not null) return conflict;

        return Ok(await LoadAsync(lot.HospitalId, ct));
    }

    // -----------------------------------------------------------------
    /// <summary>Huy moi lo da qua han (dua ve 0, ghi so cai "Expired").</summary>
    [HttpPost("discard-expired")]
    public async Task<ActionResult<InventoryDto>> DiscardExpired(
        [FromBody] DiscardExpiredDto dto, CancellationToken ct)
    {
        var scope = ResolveHospital(dto.HospitalId);
        if (scope.Error is not null) return scope.Error;
        Guid hid = scope.HospitalId;

        if (!await _db.Hospitals.AnyAsync(h => h.Id == hid, ct))
            return HospitalNotFound();

        var now = DateTimeOffset.Now;
        var today = Today(now);

        var expired = await _db.BloodInventories
            .Where(i => i.HospitalId == hid && i.UnitsAvailable > 0
                     && i.ExpiryDate != null && i.ExpiryDate < today)
            .ToListAsync(ct);

        foreach (var lot in expired)
        {
            _db.InventoryMovements.Add(InventoryStore.Movement(
                lot, -lot.UnitsAvailable, InventoryMovementReason.Expired, now, null, GetCurrentUserId()));
            lot.UnitsAvailable = 0;
            lot.UpdatedAt = now;
        }

        if (expired.Count > 0)
        {
            var conflict = await SaveAsync(ct);
            if (conflict is not null) return conflict;
        }

        return Ok(await LoadAsync(hid, ct));
    }

    // =================================================================
    // Ho tro
    // =================================================================

    private async Task<InventoryDto?> LoadAsync(Guid hospitalId, CancellationToken ct)
    {
        var hospitalName = await _db.Hospitals
            .Where(h => h.Id == hospitalId)
            .Select(h => h.Name)
            .FirstOrDefaultAsync(ct);

        if (hospitalName is null) return null;

        var now = DateTimeOffset.Now;
        var today = Today(now);

        // Muc 6.8: so ngay cung ung theo nhom / che pham.
        var forecast = await SupplyForecaster.LoadAsync(_db, hospitalId, now, ct);

        var rows = await _db.BloodInventories
            .AsNoTracking()
            .Where(i => i.HospitalId == hospitalId)
            .ToListAsync(ct);

        var components = ComponentInfo.All.Select(c =>
        {
            int soonDays = ComponentInfo.ExpiringSoonDays(c);

            var groups = AllGroups.Select(g =>
            {
                var lots = rows.Where(r => r.Component == c && r.BloodGroup == g.Group && r.RhFactor == g.Rh)
                               .ToList();
                var usable = lots.Where(l => l.UnitsAvailable > 0 && !InventoryStore.IsExpired(l, today)).ToList();
                var f = forecast.Items.GetValueOrDefault((g.Group, g.Rh, c));

                return new InventoryGroupDto
                {
                    BloodGroup = g.Group,
                    RhFactor = g.Rh,
                    BloodGroupText = FormatGroup(g.Group, g.Rh),
                    UnitsAvailable = usable.Sum(l => l.UnitsAvailable),
                    ExpiringSoonUnits = usable
                        .Where(l => l.ExpiryDate is { } d && d.DayNumber - today.DayNumber <= soonDays)
                        .Sum(l => l.UnitsAvailable),
                    ExpiredUnits = lots.Where(l => l.UnitsAvailable > 0 && InventoryStore.IsExpired(l, today))
                                       .Sum(l => l.UnitsAvailable),
                    NearestExpiry = usable.Where(l => l.ExpiryDate is not null)
                                          .Select(l => l.ExpiryDate).Min(),
                    Lots = InventoryStore.Fefo(lots.Where(l => l.UnitsAvailable > 0))
                        .Select(l => new InventoryLotDto
                        {
                            Id = l.Id,
                            Units = l.UnitsAvailable,
                            ExpiryDate = l.ExpiryDate,
                            Expired = InventoryStore.IsExpired(l, today),
                            DaysLeft = l.ExpiryDate is { } d ? d.DayNumber - today.DayNumber : null,
                            UpdatedAt = l.UpdatedAt
                        })
                        .ToList(),
                    // Khong co ton va khong tieu thu: khong co gi de du bao.
                    AvgDailyUse = f?.AvgDailyUse ?? 0,
                    DaysOfSupply = f?.DaysOfSupply,
                    SupplyStatus = (f?.Status
                                    ?? (forecast.EnoughHistory
                                        ? SupplyForecaster.Status.NoUsage
                                        : SupplyForecaster.Status.NoData)).ToString()
                };
            }).ToList();

            return new InventoryComponentDto
            {
                Component = c,
                ComponentText = ComponentInfo.Text(c),
                ShelfLifeDays = ComponentInfo.ShelfLifeDays(c),
                ExpiringSoonDays = soonDays,
                ShortageDays = ComponentInfo.ShortageDays(c),
                WatchDays = ComponentInfo.WatchDays(c),
                UnitsAvailable = groups.Sum(g => g.UnitsAvailable),
                ExpiringSoonUnits = groups.Sum(g => g.ExpiringSoonUnits),
                ExpiredUnits = groups.Sum(g => g.ExpiredUnits),
                Groups = groups
            };
        }).ToList();

        // Tong co hong cau (mau toan phan + khoi hong cau) - giong trang chu.
        var items = AllGroups.Select(g =>
        {
            var red = rows.Where(r => ComponentInfo.HasRedCells(r.Component)
                                   && r.BloodGroup == g.Group && r.RhFactor == g.Rh).ToList();
            return new InventoryItemDto
            {
                BloodGroup = g.Group,
                RhFactor = g.Rh,
                BloodGroupText = FormatGroup(g.Group, g.Rh),
                UnitsAvailable = red.Where(l => l.UnitsAvailable > 0 && !InventoryStore.IsExpired(l, today))
                                    .Sum(l => l.UnitsAvailable),
                UpdatedAt = red.Count == 0 ? null : red.Max(l => l.UpdatedAt)
            };
        }).ToList();

        return new InventoryDto
        {
            HospitalId = hospitalId,
            HospitalName = hospitalName,
            Items = items,
            Components = components,
            ExpiredUnits = components.Sum(c => c.ExpiredUnits),
            EnoughHistory = forecast.EnoughHistory,
            HistoryDays = forecast.HistoryDays,
            ForecastWindowDays = forecast.WindowDays
        };
    }

    /// <summary>Luu; tranh chap voi lan lay mau cua he thong -> 409.</summary>
    private async Task<ActionResult?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateException e) when (DbWriteConflicts.IsWriteConflict(e))
        {
            _db.ChangeTracker.Clear();
            return LotChanged();
        }
    }

    private ActionResult LotChanged() => Conflict(new
    {
        message = "Kho vừa thay đổi (hệ thống đã lấy máu cho một yêu cầu, hoặc người khác vừa sửa). "
                + "Hãy tải lại rồi thao tác lại."
    });

    /// <summary>Dieu phoi vien chi dung vao kho benh vien minh; Admin moi kho.</summary>
    private bool CanTouch(Guid hospitalId)
    {
        if (User.IsInRole("Admin")) return true;
        var claim = User.FindFirst("hospitalId")?.Value;
        return Guid.TryParse(claim, out var mine) && mine == hospitalId;
    }

    /// <summary>
    /// Xac dinh benh vien duoc thao tac.
    /// Dispatcher: luon la benh vien cua minh. Admin: bat buoc gui hospitalId.
    /// </summary>
    private (Guid HospitalId, ActionResult? Error) ResolveHospital(Guid? requested)
    {
        if (User.IsInRole("Admin"))
        {
            if (requested is { } id) return (id, null);
            return (Guid.Empty, BadRequest(new { message = "Quản trị viên cần chỉ rõ hospitalId." }));
        }

        var claim = User.FindFirst("hospitalId")?.Value;
        if (!Guid.TryParse(claim, out var mine))
            return (Guid.Empty, StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Tài khoản điều phối viên này chưa được gán bệnh viện. "
                        + "Liên hệ quản trị viên để được phân công."
            }));

        return (mine, null);
    }

    private ActionResult HospitalNotFound()
        => NotFound(new { message = "Không tìm thấy bệnh viện." });

    private Guid? GetCurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private static string FormatGroup(BloodGroup g, RhFactor rh)
        => g + (rh == RhFactor.Positive ? "+" : "-");
}
