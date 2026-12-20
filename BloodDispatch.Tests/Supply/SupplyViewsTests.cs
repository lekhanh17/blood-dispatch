using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace BloodDispatch.Tests.Supply;

// =====================================================================
// Muc 6.8 - so ngay cung ung hien o man hinh kho va trang chu dieu phoi.
// =====================================================================

public class SupplyViewsTests
{
    private static ControllerContext Dispatcher(Hospital h) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, "Dispatcher"),
                new Claim("hospitalId", h.Id.ToString())
            }, "test"))
        }
    };

    /// <summary>Benh vien da dung he thong 60 ngay va moi ngay xuat [perDay] don vi nhom / che pham nay.</summary>
    private static void History(AppDbContext db, Hospital h, double perDay, BloodComponent c,
        BloodGroup g = BloodGroup.O, RhFactor rh = RhFactor.Positive)
    {
        if (!db.BloodRequests.Local.Any(r => r.HospitalId == h.Id))
        {
            var r = TestDb.AddRequest(db, h);
            r.CreatedAt = DateTimeOffset.Now.AddDays(-60);
            r.Status = RequestStatus.Fulfilled;
        }

        int total = (int)Math.Round(perDay * 28);
        for (int i = 0; i < total; i++)
            db.InventoryMovements.Add(new InventoryMovement
            {
                Id = Guid.NewGuid(), HospitalId = h.Id, BloodGroup = g, RhFactor = rh, Component = c,
                Delta = -1, Reason = InventoryMovementReason.Issued,
                CreatedAt = DateTimeOffset.Now.AddDays(-1 - (i % 28))
            });
    }

    [Fact]
    public async Task Man_hinh_kho_co_so_ngay_cung_ung_va_nguong()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        History(db, h, 2, BloodComponent.RedCells);
        TestDb.AddLot(db, h, 10, BloodComponent.RedCells, null);     // 10 / 2 = 5 ngay -> sap thieu
        await db.SaveChangesAsync();

        var res = await new InventoryController(db, NullLogger<InventoryController>.Instance)
        { ControllerContext = Dispatcher(h) }.Get(null, default);
        var dto = Assert.IsType<InventoryDto>(Assert.IsType<OkObjectResult>(res.Result).Value);

        Assert.True(dto.EnoughHistory);
        Assert.Equal(28, dto.ForecastWindowDays);
        var red = dto.Components.Single(c => c.Component == BloodComponent.RedCells);
        Assert.Equal(7, red.ShortageDays);
        Assert.Equal(14, red.WatchDays);
        var o = red.Groups.Single(g => g.BloodGroupText == "O+");
        Assert.Equal(5.0, o.DaysOfSupply);
        Assert.Equal(2.0, o.AvgDailyUse, 6);
        Assert.Equal("Shortage", o.SupplyStatus);

        // Nhom khong ton, khong tieu thu: khong co gi de du bao
        Assert.Equal("NoUsage", red.Groups.Single(g => g.BloodGroupText == "A+").SupplyStatus);
    }

    [Fact]
    public async Task Man_hinh_kho_chua_du_du_lieu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        TestDb.AddLot(db, h, 10, BloodComponent.RedCells, null);
        await db.SaveChangesAsync();

        var res = await new InventoryController(db, NullLogger<InventoryController>.Instance)
        { ControllerContext = Dispatcher(h) }.Get(null, default);
        var dto = Assert.IsType<InventoryDto>(Assert.IsType<OkObjectResult>(res.Result).Value);

        Assert.False(dto.EnoughHistory);
        Assert.All(dto.Components.SelectMany(c => c.Groups), g =>
        {
            Assert.Equal("NoData", g.SupplyStatus);
            Assert.Null(g.DaysOfSupply);
        });
    }

    [Fact]
    public async Task Trang_chu_chi_canh_bao_sap_thieu_va_can_theo_doi_it_ngay_truoc()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        History(db, h, 2, BloodComponent.RedCells, BloodGroup.O);
        TestDb.AddLot(db, h, 20, BloodComponent.RedCells, null, BloodGroup.O);   // 10 ngay -> theo doi

        History(db, h, 1, BloodComponent.RedCells, BloodGroup.A);
        TestDb.AddLot(db, h, 3, BloodComponent.RedCells, null, BloodGroup.A);    // 3 ngay -> sap thieu

        History(db, h, 1, BloodComponent.Plasma, BloodGroup.B);
        TestDb.AddLot(db, h, 100, BloodComponent.Plasma, TestDb.Day(300), BloodGroup.B);  // >= 60 -> on

        History(db, h, 1, BloodComponent.WholeBlood, BloodGroup.AB);
        TestDb.AddLot(db, h, 1, BloodComponent.WholeBlood, null, BloodGroup.AB);  // 1 ngay -> sap thieu
        await db.SaveChangesAsync();

        var res = await new DispatcherHomeController(db) { ControllerContext = Dispatcher(h) }.GetHome(null, default);
        var home = Assert.IsType<DispatcherHomeDto>(Assert.IsType<OkObjectResult>(res.Result).Value);

        Assert.True(home.SupplyForecastReady);
        Assert.Equal(new[] { "AB+", "A+", "O+" }, home.SupplyAlerts.Select(a => a.BloodGroupText).ToArray());
        Assert.Equal(new[] { "Shortage", "Shortage", "Watch" }, home.SupplyAlerts.Select(a => a.Status).ToArray());
        var o = home.SupplyAlerts.Last();
        Assert.Equal(10.0, o.DaysOfSupply);
        Assert.Equal(20, o.UnitsAvailable);
        Assert.Equal("Khối hồng cầu", o.ComponentText);
    }

    [Fact]
    public async Task Trang_chu_admin_xem_tat_ca_khong_co_canh_bao()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        History(db, h, 1, BloodComponent.RedCells);
        await db.SaveChangesAsync();

        var admin = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.Role, "Admin")
                }, "test"))
            }
        };
        var res = await new DispatcherHomeController(db) { ControllerContext = admin }.GetHome(null, default);
        var home = Assert.IsType<DispatcherHomeDto>(Assert.IsType<OkObjectResult>(res.Result).Value);

        Assert.Empty(home.SupplyAlerts);
        Assert.False(home.SupplyForecastReady);
    }

    [Fact]
    public void Hop_dong_JSON_cac_truong_moi()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        web.Converters.Add(new JsonStringEnumConverter());

        var home = JsonSerializer.SerializeToElement(new DispatcherHomeDto
        {
            SupplyForecastReady = true,
            SupplyAlerts = new() { new SupplyAlertDto { BloodGroupText = "O+", Component = BloodComponent.RedCells, ComponentText = "Khối hồng cầu", UnitsAvailable = 3, AvgDailyUse = 1.5, DaysOfSupply = 2.0, Status = "Shortage" } }
        }, web);
        Assert.True(home.GetProperty("supplyForecastReady").GetBoolean());
        var a = home.GetProperty("supplyAlerts")[0];
        Assert.Equal("RedCells", a.GetProperty("component").GetString());
        Assert.Equal(2.0, a.GetProperty("daysOfSupply").GetDouble());
        Assert.Equal(1.5, a.GetProperty("avgDailyUse").GetDouble());
        Assert.Equal("Shortage", a.GetProperty("status").GetString());

        var group = JsonSerializer.SerializeToElement(new InventoryGroupDto { DaysOfSupply = null, AvgDailyUse = 0, SupplyStatus = "NoData" }, web);
        Assert.Equal(JsonValueKind.Null, group.GetProperty("daysOfSupply").ValueKind);
        Assert.Equal("NoData", group.GetProperty("supplyStatus").GetString());

        var inv = JsonSerializer.SerializeToElement(new InventoryDto { EnoughHistory = true, HistoryDays = 40, ForecastWindowDays = 28 }, web);
        Assert.True(inv.GetProperty("enoughHistory").GetBoolean());
        Assert.Equal(28, inv.GetProperty("forecastWindowDays").GetInt32());

        var comp = JsonSerializer.SerializeToElement(new InventoryComponentDto { ShortageDays = 2, WatchDays = 3 }, web);
        Assert.Equal(2, comp.GetProperty("shortageDays").GetInt32());
        Assert.Equal(3, comp.GetProperty("watchDays").GetInt32());
    }
}
