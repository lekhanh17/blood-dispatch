using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Migrations;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace BloodDispatch.Tests.Inventory;

// =====================================================================
// Muc 6.4 - che pham hien dung o cac man hinh, migration dat dung mac dinh,
// va hop dong JSON voi ung dung.
// =====================================================================

public class ComponentViewsTests
{
    private static ControllerContext Ctx(params Claim[] claims) => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
    };

    private static ControllerContext Dispatcher(Hospital h) => Ctx(
        new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
        new Claim(ClaimTypes.Role, "Dispatcher"),
        new Claim("hospitalId", h.Id.ToString()));

    [Fact]
    public async Task Tao_yeu_cau_huyet_tuong_va_doc_lai_dung_che_pham()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();
        var api = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier())) { ControllerContext = Dispatcher(h) };

        var res = await api.Create(new CreateRequestDto
        {
            HospitalId = h.Id, BloodGroup = BloodGroup.AB, RhFactor = RhFactor.Positive,
            Component = BloodComponent.Plasma, UnitsNeeded = 2,
            Deadline = DateTimeOffset.Now.AddHours(4), Priority = RequestPriority.Urgent
        }, default);

        var dto = Assert.IsType<BloodRequestDto>(Assert.IsType<CreatedAtActionResult>(res.Result).Value);
        Assert.Equal(BloodComponent.Plasma, dto.Component);
        Assert.Equal("Huyết tương tươi đông lạnh", dto.ComponentText);
        Assert.Equal(BloodComponent.Plasma, (await db.BloodRequests.AsNoTracking().SingleAsync()).Component);
    }

    [Fact]
    public async Task Tao_yeu_cau_che_pham_la_bi_tu_choi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();
        var api = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier())) { ControllerContext = Dispatcher(h) };

        var res = await api.Create(new CreateRequestDto
        {
            HospitalId = h.Id, BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive,
            Component = (BloodComponent)42, UnitsNeeded = 1,
            Deadline = DateTimeOffset.Now.AddHours(4), Priority = RequestPriority.Urgent
        }, default);

        Assert.IsType<BadRequestObjectResult>(res.Result);
        Assert.Empty(await db.BloodRequests.ToListAsync());
    }

    [Fact]
    public void Khong_gui_che_pham_thi_la_mau_toan_phan()
    {
        var dto = JsonSerializer.Deserialize<CreateRequestDto>(
            "{\"bloodGroup\":\"O\",\"rhFactor\":\"Positive\",\"unitsNeeded\":1}", Web)!;
        Assert.Equal(BloodComponent.WholeBlood, dto.Component);

        var plasma = JsonSerializer.Deserialize<CreateRequestDto>(
            "{\"bloodGroup\":\"O\",\"rhFactor\":\"Positive\",\"component\":\"Plasma\",\"unitsNeeded\":1}", Web)!;
        Assert.Equal(BloodComponent.Plasma, plasma.Component);
    }

    [Fact]
    public async Task Trang_chu_dieu_phoi_hien_che_pham_va_kho_hong_cau_con_han()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        r.Component = BloodComponent.Platelets;
        TestDb.AddLot(db, h, 3, BloodComponent.RedCells, TestDb.Day(5));
        TestDb.AddLot(db, h, 2, BloodComponent.WholeBlood, null);
        TestDb.AddLot(db, h, 8, BloodComponent.WholeBlood, TestDb.Day(-1));
        TestDb.AddLot(db, h, 9, BloodComponent.Plasma, TestDb.Day(90));
        await db.SaveChangesAsync();

        var res = await new DispatcherHomeController(db) { ControllerContext = Dispatcher(h) }.GetHome(null, default);
        var home = Assert.IsType<DispatcherHomeDto>(Assert.IsType<OkObjectResult>(res.Result).Value);

        var item = home.ActionItems.Single(a => a.RequestId == r.Id);
        Assert.Equal(BloodComponent.Platelets, item.Component);
        Assert.Equal("Khối tiểu cầu", item.ComponentText);
        Assert.Equal(5, home.Inventory.Single(i => i.BloodGroupText == "O+").UnitsAvailable);
    }

    [Fact]
    public async Task Nguoi_hien_thay_benh_vien_thieu_theo_kho_con_han()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        // Con 1 don vi dung duoc (lo 10 don vi da qua han) -> duoi nguong 5 -> thieu
        TestDb.AddLot(db, h, 1, BloodComponent.WholeBlood, TestDb.Day(5));
        TestDb.AddLot(db, h, 10, BloodComponent.RedCells, TestDb.Day(-1));
        await db.SaveChangesAsync();

        var api = new DonorHomeController(db) { ControllerContext = Ctx(new Claim(ClaimTypes.NameIdentifier, me.UserId.ToString())) };
        var res = await api.Get(default);
        var home = Assert.IsType<DonorHomeDto>(Assert.IsType<OkObjectResult>(res.Result).Value);

        var shortage = Assert.Single(home.Shortages, s => s.BloodGroupText == "O+");
        Assert.Equal(1, shortage.UnitsAvailable);
    }

    [Theory]
    [InlineData(BloodComponent.Platelets, 14)]
    [InlineData(BloodComponent.Plasma, 14)]
    [InlineData(BloodComponent.WholeBlood, 84)]
    [InlineData(null, 84)]
    public async Task Ngay_duoc_hien_lai_theo_loai_da_hien(BloodComponent? last, int days)
    {
        using var db = TestDb.Create();
        var me = TestDb.AddDonor(db);
        me.LastDonationDate = TestDb.Day(-3);
        me.LastDonationComponent = last;
        await db.SaveChangesAsync();

        var api = new DonorsController(db) { ControllerContext = Ctx(new Claim(ClaimTypes.NameIdentifier, me.UserId.ToString())) };
        var res = await api.GetMe(default);
        var dto = Assert.IsType<DonorProfileDto>(Assert.IsType<OkObjectResult>(res.Result).Value);

        Assert.Equal(TestDb.Day(-3 + days), dto.NextEligibleDate);
        Assert.False(dto.EligibleNow);
    }

    // ---------------------------------------------------------------
    // Migration
    // ---------------------------------------------------------------

    [Fact]
    public void Migration_dat_du_lieu_cu_la_mau_toan_phan_khong_phai_0()
    {
        var ops = new InventoryLotsAndComponents().UpOperations.ToList();

        var componentCols = ops.OfType<AddColumnOperation>().Where(o => o.Name == "Component").ToList();
        Assert.Equal(new[] { "BloodInventories", "BloodRequests", "Donations" },
                     componentCols.Select(c => c.Table).OrderBy(t => t).ToArray());
        Assert.All(componentCols, c =>
        {
            Assert.False(c.IsNullable);
            Assert.Equal((int)BloodComponent.WholeBlood, c.DefaultValue);
        });

        var last = ops.OfType<AddColumnOperation>().Single(o => o.Name == "LastDonationComponent");
        Assert.True(last.IsNullable);
        Assert.Null(last.DefaultValue);

        // Chi muc cu bi bo truoc khi tao chi muc moi theo lo
        var drop = ops.OfType<DropIndexOperation>().Single();
        Assert.Equal("IX_BloodInventories_HospitalId_BloodGroup_RhFactor", drop.Name);
        var create = ops.OfType<CreateIndexOperation>().Single(o => o.Table == "BloodInventories");
        Assert.True(create.IsUnique);
        Assert.Equal(new[] { "HospitalId", "BloodGroup", "RhFactor", "Component", "ExpiryDate" }, create.Columns);
        Assert.True(ops.IndexOf(drop) < ops.IndexOf(create));
    }

    // ---------------------------------------------------------------
    // Hop dong JSON
    // ---------------------------------------------------------------

    private static readonly JsonSerializerOptions Web = CreateWeb();

    private static JsonSerializerOptions CreateWeb()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }

    [Fact]
    public void Kho_theo_lo_co_cac_khoa_ung_dung_doc()
    {
        var dto = new InventoryDto
        {
            ExpiredUnits = 2,
            Components = new()
            {
                new InventoryComponentDto
                {
                    Component = BloodComponent.Platelets, ComponentText = "Khối tiểu cầu",
                    ShelfLifeDays = 5, ExpiringSoonDays = 1, UnitsAvailable = 3, ExpiringSoonUnits = 1, ExpiredUnits = 2,
                    Groups = new()
                    {
                        new InventoryGroupDto
                        {
                            BloodGroup = BloodGroup.O, RhFactor = RhFactor.Negative, BloodGroupText = "O-",
                            UnitsAvailable = 3, ExpiringSoonUnits = 1, ExpiredUnits = 2, NearestExpiry = new DateOnly(2026, 12, 21),
                            Lots = new() { new InventoryLotDto { Id = Guid.NewGuid(), Units = 3, ExpiryDate = new DateOnly(2026, 12, 21), DaysLeft = 1 } }
                        }
                    }
                }
            }
        };

        var json = JsonSerializer.SerializeToElement(dto, Web);
        Assert.Equal(2, json.GetProperty("expiredUnits").GetInt32());
        var c = json.GetProperty("components")[0];
        Assert.Equal("Platelets", c.GetProperty("component").GetString());
        Assert.Equal(5, c.GetProperty("shelfLifeDays").GetInt32());
        Assert.Equal(1, c.GetProperty("expiringSoonDays").GetInt32());
        var g = c.GetProperty("groups")[0];
        Assert.Equal("O-", g.GetProperty("bloodGroupText").GetString());
        Assert.Equal("Negative", g.GetProperty("rhFactor").GetString());
        Assert.Equal("2026-12-21", g.GetProperty("nearestExpiry").GetString());
        var lot = g.GetProperty("lots")[0];
        Assert.Equal("2026-12-21", lot.GetProperty("expiryDate").GetString());
        Assert.Equal(1, lot.GetProperty("daysLeft").GetInt32());
        Assert.False(lot.GetProperty("expired").GetBoolean());

        var add = JsonSerializer.Deserialize<AddLotDto>(
            "{\"bloodGroup\":\"O\",\"rhFactor\":\"Negative\",\"component\":\"Platelets\",\"units\":3,\"expiryDate\":\"2026-12-24\"}", Web)!;
        Assert.Equal(BloodComponent.Platelets, add.Component);
        Assert.Equal(new DateOnly(2026, 12, 24), add.ExpiryDate);

        var adjust = JsonSerializer.Deserialize<AdjustLotDto>("{\"units\":1,\"expectedUnits\":3,\"reason\":\"Expired\"}", Web)!;
        Assert.Equal(InventoryMovementReason.Expired, adjust.Reason);
    }
}
