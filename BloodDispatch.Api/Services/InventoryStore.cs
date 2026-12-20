using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// DOC / GHI KHO THEO LO (muc 6.4)
//
// Gom moi quy tac kho vao mot cho de dieu phoi, trang chu va man hinh kho
// hieu "con dung duoc" giong het nhau:
//   - Lo dung duoc: con don vi va CHUA qua han (ExpiryDate >= hom nay).
//     Lo khong ro han (du lieu cu) van dung duoc.
//   - Lay mau theo FEFO: lo het han som nhat ra truoc, lo khong ro han
//     lay sau cung - giam mau bi bo vi qua han.
//   - Moi lan lay / nhap / huy ghi mot dong InventoryMovement.
// Cac ham khong tu SaveChanges: noi goi luu trong giao dich cua minh.
// =====================================================================

public static class InventoryStore
{
    /// <summary>Lo con dung duoc vao ngay [today].</summary>
    public static IQueryable<BloodInventory> Usable(this IQueryable<BloodInventory> q, DateOnly today) =>
        q.Where(i => i.UnitsAvailable > 0 && (i.ExpiryDate == null || i.ExpiryDate >= today));

    public static bool IsExpired(BloodInventory lot, DateOnly today) =>
        lot.ExpiryDate is { } d && d < today;

    /// <summary>Thu tu FEFO: co han truoc (han som truoc), khong ro han sau cung.</summary>
    public static IEnumerable<BloodInventory> Fefo(IEnumerable<BloodInventory> lots) =>
        lots.OrderBy(l => l.ExpiryDate is null ? 1 : 0)
            .ThenBy(l => l.ExpiryDate)
            .ThenBy(l => l.Id);

    /// <summary>
    /// Lay toi da [units] don vi dung nhom / che pham theo FEFO. Tra ve so
    /// da lay. Ghi so cai "Issued" cho tung lo.
    /// </summary>
    public static async Task<int> TakeAsync(
        AppDbContext db,
        Guid hospitalId, BloodGroup group, RhFactor rh, BloodComponent component,
        int units, DateOnly today, DateTimeOffset now,
        Guid? requestId, Guid? userId, CancellationToken ct)
    {
        if (units <= 0) return 0;

        var lots = await db.BloodInventories
            .Where(i => i.HospitalId == hospitalId
                     && i.BloodGroup == group
                     && i.RhFactor == rh
                     && i.Component == component)
            .Usable(today)
            .ToListAsync(ct);

        int taken = 0;
        foreach (var lot in Fefo(lots))
        {
            if (taken >= units) break;

            int take = Math.Min(lot.UnitsAvailable, units - taken);
            lot.UnitsAvailable -= take;
            lot.UpdatedAt = now;
            taken += take;

            db.InventoryMovements.Add(Movement(lot, -take, InventoryMovementReason.Issued, now, requestId, userId));
        }

        return taken;
    }

    public static InventoryMovement Movement(
        BloodInventory lot, int delta, InventoryMovementReason reason,
        DateTimeOffset now, Guid? requestId, Guid? userId) => new()
        {
            Id = Guid.NewGuid(),
            HospitalId = lot.HospitalId,
            BloodGroup = lot.BloodGroup,
            RhFactor = lot.RhFactor,
            Component = lot.Component,
            ExpiryDate = lot.ExpiryDate,
            Delta = delta,
            Reason = reason,
            BloodRequestId = requestId,
            UserId = userId,
            CreatedAt = now
        };

    /// <summary>Ton kho co hong cau (mau toan phan + khoi hong cau) con dung duoc.</summary>
    public sealed record RedCellStock(int Units, bool HasData, DateTimeOffset? UpdatedAt);

    /// <summary>
    /// Ton kho co hong cau theo (benh vien, nhom, Rh) - cho trang chu dieu
    /// phoi vien va goi y "benh vien dang thieu" cua nguoi hien. HasData =
    /// benh vien da tung nhap so lieu nhom nay (ke ca dang la 0 / da het han).
    /// </summary>
    public static async Task<Dictionary<(Guid HospitalId, BloodGroup Group, RhFactor Rh), RedCellStock>>
        RedCellStockAsync(AppDbContext db, IReadOnlyCollection<Guid> hospitalIds, DateOnly today, CancellationToken ct)
    {
        var rows = await db.BloodInventories
            .AsNoTracking()
            .Where(i => hospitalIds.Contains(i.HospitalId)
                     && (i.Component == BloodComponent.WholeBlood || i.Component == BloodComponent.RedCells))
            .Select(i => new { i.HospitalId, i.BloodGroup, i.RhFactor, i.UnitsAvailable, i.ExpiryDate, i.UpdatedAt })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => (r.HospitalId, r.BloodGroup, r.RhFactor))
            .ToDictionary(
                g => g.Key,
                g => new RedCellStock(
                    g.Where(r => r.UnitsAvailable > 0 && (r.ExpiryDate == null || r.ExpiryDate >= today))
                     .Sum(r => r.UnitsAvailable),
                    true,
                    g.Max(r => (DateTimeOffset?)r.UpdatedAt)));
    }
}
