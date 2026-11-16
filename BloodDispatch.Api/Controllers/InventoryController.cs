using System.Security.Claims;
using BloodDispatch.Api.Dtos;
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
// Dieu phoi vien xem va nhap so don vi ton kho cua benh vien minh.
// DispatchService doc so nay o BUOC 0: lay mau tu kho truoc, chi goi
// nguoi hien cho phan con thieu.
//
// Phan quyen giong RequestsController:
//   - Dispatcher: chi xem / sua kho benh vien minh truc thuoc
//   - Admin     : xem / sua kho bat ky, phai chi ro hospitalId
//
// Chong ghi de: moi dong gui kem ExpectedUnits (so luc mo man hinh).
// Neu he thong vua lay mau tu kho trong luc dang sua thi tu choi luu,
// bat dieu phoi vien tai lai - tranh "hoi sinh" mau da cap cho benh nhan.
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

    // -----------------------------------------------------------------
    /// <summary>Ton kho 8 nhom mau cua benh vien.</summary>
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
    /// Cap nhat so don vi ton kho. Chi can gui nhung nhom co thay doi.
    /// Tra ve ton kho moi day du 8 nhom.
    /// </summary>
    [HttpPut]
    public async Task<ActionResult<InventoryDto>> Update(
        [FromBody] UpdateInventoryDto dto, CancellationToken ct)
    {
        var scope = ResolveHospital(dto.HospitalId);
        if (scope.Error is not null) return scope.Error;
        Guid hid = scope.HospitalId;

        if (!await _db.Hospitals.AnyAsync(h => h.Id == hid, ct))
            return HospitalNotFound();

        // --- Kiem tra dau vao ---
        foreach (var item in dto.Items)
        {
            if (!Enum.IsDefined(item.BloodGroup) || !Enum.IsDefined(item.RhFactor))
                return BadRequest(new { message = "Nhom mau khong hop le." });
        }

        bool duplicated = dto.Items
            .GroupBy(i => (i.BloodGroup, i.RhFactor))
            .Any(g => g.Count() > 1);
        if (duplicated)
            return BadRequest(new { message = "Mot nhom mau bi gui nhieu lan." });

        // --- Doc cac dong hien co (co theo doi thay doi) ---
        var rows = await _db.BloodInventories
            .Where(i => i.HospitalId == hid)
            .ToListAsync(ct);

        var byKey = rows.ToDictionary(r => (r.BloodGroup, r.RhFactor));

        // --- Chong ghi de: so trong CSDL phai bang so ung dung da thay ---
        var conflicts = dto.Items
            .Where(i => (byKey.TryGetValue((i.BloodGroup, i.RhFactor), out var r)
                            ? r.UnitsAvailable : 0) != i.ExpectedUnits)
            .Select(i => FormatGroup(i.BloodGroup, i.RhFactor))
            .ToList();

        if (conflicts.Count > 0)
            return Conflict(new
            {
                message = $"Kho nhom {string.Join(", ", conflicts)} vua thay doi "
                        + "(he thong da lay mau cho mot yeu cau). Hay tai lai roi nhap lai."
            });

        // --- Ghi ---
        var now = DateTimeOffset.Now;
        var changes = new List<string>();

        foreach (var item in dto.Items)
        {
            var key = (item.BloodGroup, item.RhFactor);

            if (byKey.TryGetValue(key, out var row))
            {
                if (row.UnitsAvailable == item.UnitsAvailable) continue;

                changes.Add($"{FormatGroup(key.BloodGroup, key.RhFactor)} {row.UnitsAvailable}->{item.UnitsAvailable}");
                row.UnitsAvailable = item.UnitsAvailable;
                row.UpdatedAt = now;
            }
            else
            {
                if (item.UnitsAvailable == 0) continue;  // khong tao dong rong

                changes.Add($"{FormatGroup(key.BloodGroup, key.RhFactor)} 0->{item.UnitsAvailable}");
                _db.BloodInventories.Add(new BloodInventory
                {
                    Id = Guid.NewGuid(),
                    HospitalId = hid,
                    BloodGroup = item.BloodGroup,
                    RhFactor = item.RhFactor,
                    UnitsAvailable = item.UnitsAvailable,
                    UpdatedAt = now
                });
            }
        }

        if (changes.Count > 0)
        {
            await _db.SaveChangesAsync(ct);

            // Chua co bang lich su kho: ghi log de con truy vet duoc ai sua gi
            _logger.LogInformation(
                "Nguoi dung {UserId} cap nhat kho benh vien {HospitalId}: {Changes}",
                GetCurrentUserId(), hid, string.Join(", ", changes));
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

        var rows = await _db.BloodInventories
            .AsNoTracking()
            .Where(i => i.HospitalId == hospitalId)
            .ToListAsync(ct);

        var byKey = rows.ToDictionary(r => (r.BloodGroup, r.RhFactor));

        return new InventoryDto
        {
            HospitalId = hospitalId,
            HospitalName = hospitalName,
            Items = AllGroups.Select(g =>
            {
                byKey.TryGetValue((g.Group, g.Rh), out var row);
                return new InventoryItemDto
                {
                    BloodGroup = g.Group,
                    RhFactor = g.Rh,
                    BloodGroupText = FormatGroup(g.Group, g.Rh),
                    UnitsAvailable = row?.UnitsAvailable ?? 0,
                    UpdatedAt = row?.UpdatedAt
                };
            }).ToList()
        };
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
            return (Guid.Empty, BadRequest(new { message = "Quan tri vien can chi ro hospitalId." }));
        }

        var claim = User.FindFirst("hospitalId")?.Value;
        if (!Guid.TryParse(claim, out var mine))
            return (Guid.Empty, StatusCode(StatusCodes.Status403Forbidden, new
            {
                message = "Tai khoan dieu phoi vien nay chua duoc gan benh vien. "
                        + "Lien he quan tri vien de duoc phan cong."
            }));

        return (mine, null);
    }

    private ActionResult HospitalNotFound()
        => NotFound(new { message = "Khong tim thay benh vien." });

    private Guid GetCurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : Guid.Empty;
    }

    private static string FormatGroup(BloodGroup g, RhFactor rh)
        => g + (rh == RhFactor.Positive ? "+" : "-");
}