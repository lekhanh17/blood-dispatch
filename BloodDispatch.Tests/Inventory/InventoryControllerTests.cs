using System.Security.Claims;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BloodDispatch.Tests.Inventory;

// =====================================================================
// Muc 6.4 - API kho theo lo: xem, nhap lo, sua lo, huy lo qua han.
// =====================================================================

public class InventoryControllerTests
{
    private static InventoryController As(AppDbContext db, Hospital? dispatcherOf, bool admin = false)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) };
        if (admin) claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        else
        {
            claims.Add(new Claim(ClaimTypes.Role, "Dispatcher"));
            if (dispatcherOf is not null) claims.Add(new Claim("hospitalId", dispatcherOf.Id.ToString()));
        }

        return new InventoryController(db, NullLogger<InventoryController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
            }
        };
    }

    private static InventoryDto Ok(ActionResult<InventoryDto> r) =>
        Assert.IsType<InventoryDto>(Assert.IsType<OkObjectResult>(r.Result).Value);

    private static int Status(ActionResult<InventoryDto> r) => r.Result switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        _ => -1
    };

    private static InventoryGroupDto Group(InventoryDto dto, BloodComponent c, string group) =>
        dto.Components.Single(x => x.Component == c).Groups.Single(g => g.BloodGroupText == group);

    // ---------------------------------------------------------------

    [Fact]
    public async Task Xem_kho_du_4_che_pham_8_nhom_va_tach_con_han_sap_het_qua_han()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        TestDb.AddLot(db, h, 4, BloodComponent.WholeBlood, null);              // lo cu
        TestDb.AddLot(db, h, 2, BloodComponent.WholeBlood, TestDb.Day(3));     // sap het (<= 7)
        TestDb.AddLot(db, h, 5, BloodComponent.WholeBlood, TestDb.Day(30));
        TestDb.AddLot(db, h, 6, BloodComponent.WholeBlood, TestDb.Day(-1));    // qua han
        TestDb.AddLot(db, h, 1, BloodComponent.Platelets, TestDb.Day(1));      // sap het (<= 1)
        TestDb.AddLot(db, h, 0, BloodComponent.RedCells, TestDb.Day(10));      // lo rong: khong hien
        await db.SaveChangesAsync();

        var dto = Ok(await As(db, h).Get(null, default));

        Assert.Equal(4, dto.Components.Count);
        Assert.All(dto.Components, c => Assert.Equal(8, c.Groups.Count));

        var o = Group(dto, BloodComponent.WholeBlood, "O+");
        Assert.Equal(11, o.UnitsAvailable);
        Assert.Equal(2, o.ExpiringSoonUnits);
        Assert.Equal(6, o.ExpiredUnits);
        Assert.Equal(TestDb.Day(3), o.NearestExpiry);
        // FEFO: qua han / han som truoc, lo cu (khong ro han) cuoi cung
        Assert.Equal(new int?[] { -1, 3, 30, null }, o.Lots.Select(l => l.DaysLeft).ToArray());
        Assert.True(o.Lots[0].Expired);

        Assert.Equal(1, Group(dto, BloodComponent.Platelets, "O+").ExpiringSoonUnits);
        Assert.Empty(Group(dto, BloodComponent.RedCells, "O+").Lots);
        Assert.Equal(6, dto.ExpiredUnits);

        // "Items" (the trang chu): chi co hong cau con dung duoc - khong tinh tieu cau
        Assert.Equal(11, dto.Items.Single(i => i.BloodGroupText == "O+").UnitsAvailable);
        // Tieu cau song 5 ngay: canh bao truoc 1 ngay; han goi y 5 ngay.
        var platelets = dto.Components.Single(c => c.Component == BloodComponent.Platelets);
        Assert.Equal(1, platelets.ExpiringSoonDays);
        Assert.Equal(5, platelets.ShelfLifeDays);
    }

    [Fact]
    public async Task Nhap_lo_khong_go_han_dung_han_goi_y_va_cong_don_cung_han()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();
        var api = As(db, h);

        var add = new AddLotDto { BloodGroup = BloodGroup.A, RhFactor = RhFactor.Negative, Component = BloodComponent.Platelets, Units = 3 };
        Ok(await api.AddLot(add, default));
        var dto = Ok(await api.AddLot(add, default));   // lan 2 cung han -> cong don

        var g = Group(dto, BloodComponent.Platelets, "A-");
        var lot = Assert.Single(g.Lots);
        Assert.Equal(6, lot.Units);
        Assert.Equal(TestDb.Day(ComponentInfo.ShelfLifeDays(BloodComponent.Platelets)), lot.ExpiryDate);

        var moves = await db.InventoryMovements.AsNoTracking().ToListAsync();
        Assert.Equal(2, moves.Count);
        Assert.All(moves, m => { Assert.Equal(InventoryMovementReason.Received, m.Reason); Assert.Equal(3, m.Delta); Assert.NotNull(m.UserId); });
    }

    [Fact]
    public async Task Nhap_lo_khac_han_tao_lo_rieng()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();
        var api = As(db, h);

        Ok(await api.AddLot(new AddLotDto { BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive, Component = BloodComponent.RedCells, Units = 2, ExpiryDate = TestDb.Day(10) }, default));
        var dto = Ok(await api.AddLot(new AddLotDto { BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive, Component = BloodComponent.RedCells, Units = 4, ExpiryDate = TestDb.Day(20) }, default));

        var g = Group(dto, BloodComponent.RedCells, "O+");
        Assert.Equal(2, g.Lots.Count);
        Assert.Equal(6, g.UnitsAvailable);
    }

    [Theory]
    [InlineData(-1, 3)]     // han trong qua khu
    [InlineData(6, 3)]      // tieu cau han 6 ngay: vuot 5 ngay bao quan
    [InlineData(2, 0)]      // so don vi 0
    [InlineData(2, 501)]    // qua lon
    public async Task Nhap_lo_sai_bi_tu_choi_va_khong_ghi_gi(int days, int units)
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();

        var r = await As(db, h).AddLot(new AddLotDto
        {
            BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive, Component = BloodComponent.Platelets,
            Units = units, ExpiryDate = TestDb.Day(days)
        }, default);

        Assert.Equal(400, Status(r));
        Assert.Empty(await db.BloodInventories.ToListAsync());
        Assert.Empty(await db.InventoryMovements.ToListAsync());
    }

    [Fact]
    public async Task Nhap_lo_che_pham_hoac_nhom_la_bi_tu_choi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();
        var api = As(db, h);

        Assert.Equal(400, Status(await api.AddLot(new AddLotDto { BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive, Component = (BloodComponent)0, Units = 1 }, default)));
        Assert.Equal(400, Status(await api.AddLot(new AddLotDto { BloodGroup = (BloodGroup)9, RhFactor = RhFactor.Positive, Component = BloodComponent.Plasma, Units = 1 }, default)));
    }

    [Fact]
    public async Task Sua_lo_kiem_ke_ghi_so_cai_dung_chenh_lech()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var lot = TestDb.AddLot(db, h, 5, expiry: TestDb.Day(10));
        await db.SaveChangesAsync();

        var dto = Ok(await As(db, h).AdjustLot(lot.Id, new AdjustLotDto { Units = 3, ExpectedUnits = 5, Reason = InventoryMovementReason.Issued }, default));

        Assert.Equal(3, Group(dto, BloodComponent.WholeBlood, "O+").UnitsAvailable);
        var m = await db.InventoryMovements.AsNoTracking().SingleAsync();
        Assert.Equal(-2, m.Delta);
        Assert.Equal(InventoryMovementReason.Issued, m.Reason);
    }

    [Fact]
    public async Task Sua_lo_khi_so_da_doi_thi_409_khong_ghi_de()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var lot = TestDb.AddLot(db, h, 5, expiry: TestDb.Day(10));
        await db.SaveChangesAsync();

        var r = await As(db, h).AdjustLot(lot.Id, new AdjustLotDto { Units = 8, ExpectedUnits = 4 }, default);

        Assert.Equal(409, Status(r));
        Assert.Equal(5, (await db.BloodInventories.AsNoTracking().SingleAsync()).UnitsAvailable);
    }

    [Fact]
    public async Task Da_phat_va_huy_chi_duoc_giam()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var lot = TestDb.AddLot(db, h, 5, expiry: TestDb.Day(10));
        await db.SaveChangesAsync();
        var api = As(db, h);

        Assert.Equal(400, Status(await api.AdjustLot(lot.Id, new AdjustLotDto { Units = 7, ExpectedUnits = 5, Reason = InventoryMovementReason.Issued }, default)));
        Assert.Equal(400, Status(await api.AdjustLot(lot.Id, new AdjustLotDto { Units = 7, ExpectedUnits = 5, Reason = InventoryMovementReason.Expired }, default)));
        Assert.Equal(400, Status(await api.AdjustLot(lot.Id, new AdjustLotDto { Units = 4, ExpectedUnits = 5, Reason = InventoryMovementReason.Received }, default)));
        Assert.Equal(200, Status(await api.AdjustLot(lot.Id, new AdjustLotDto { Units = 7, ExpectedUnits = 5, Reason = InventoryMovementReason.Adjusted }, default)));
    }

    [Fact]
    public async Task Khong_sua_duoc_lo_cua_benh_vien_khac()
    {
        using var db = TestDb.Create();
        var mine = TestDb.AddHospital(db, "Cua toi");
        var other = TestDb.AddHospital(db, "Benh vien khac");
        var lot = TestDb.AddLot(db, other, 5, expiry: TestDb.Day(10));
        await db.SaveChangesAsync();

        var r = await As(db, mine).AdjustLot(lot.Id, new AdjustLotDto { Units = 0, ExpectedUnits = 5 }, default);

        Assert.Equal(404, Status(r));
        Assert.Equal(5, (await db.BloodInventories.AsNoTracking().SingleAsync()).UnitsAvailable);
    }

    [Fact]
    public async Task Huy_lo_qua_han_dua_ve_0_va_ghi_so_cai()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var old1 = TestDb.AddLot(db, h, 4, BloodComponent.Platelets, TestDb.Day(-1));
        var old2 = TestDb.AddLot(db, h, 2, BloodComponent.RedCells, TestDb.Day(-30));
        var fresh = TestDb.AddLot(db, h, 3, BloodComponent.RedCells, TestDb.Day(0));
        var legacy = TestDb.AddLot(db, h, 1, BloodComponent.WholeBlood, null);
        await db.SaveChangesAsync();

        var dto = Ok(await As(db, h).DiscardExpired(new DiscardExpiredDto(), default));

        Assert.Equal(0, dto.ExpiredUnits);
        var lots = await db.BloodInventories.AsNoTracking().ToDictionaryAsync(l => l.Id);
        Assert.Equal(0, lots[old1.Id].UnitsAvailable);
        Assert.Equal(0, lots[old2.Id].UnitsAvailable);
        Assert.Equal(3, lots[fresh.Id].UnitsAvailable);
        Assert.Equal(1, lots[legacy.Id].UnitsAvailable);

        var moves = await db.InventoryMovements.AsNoTracking().ToListAsync();
        Assert.Equal(2, moves.Count);
        Assert.All(moves, m => Assert.Equal(InventoryMovementReason.Expired, m.Reason));
        Assert.Equal(-6, moves.Sum(m => m.Delta));
    }

    [Fact]
    public async Task Phan_quyen_giu_nhu_cu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();

        // Admin phai chi ro benh vien
        Assert.Equal(400, Status(await As(db, null, admin: true).Get(null, default)));
        Assert.Equal(200, Status(await As(db, null, admin: true).Get(h.Id, default)));
        // Dieu phoi vien chua gan benh vien
        Assert.Equal(403, Status(await As(db, null).Get(null, default)));
        Assert.Equal(403, Status(await As(db, null).AddLot(new AddLotDto { BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive, Component = BloodComponent.Plasma, Units = 1 }, default)));
    }
}
