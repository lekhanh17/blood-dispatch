using System.Security.Claims;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BloodDispatch.Tests.Calls;

// =====================================================================
// Muc 6.2 - phia dieu phoi vien thay viec nguoi hien bao huy:
//   - Trang chu: muc "Can xu ly ngay" co so nguoi vua huy
//   - Chi tiet yeu cau: dem so nguoi huy va hien ly do
// =====================================================================

public class DispatcherCancelViewTests
{
    private static ControllerContext AsDispatcherOf(Hospital h) => new()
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

    private static async Task<ActionItemDto?> HomeItemFor(AppDbContext db, Hospital h, BloodRequest req)
    {
        var controller = new DispatcherHomeController(db) { ControllerContext = AsDispatcherOf(h) };
        var result = await controller.GetHome(null, default);
        var home = Assert.IsType<DispatcherHomeDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        return home.ActionItems.FirstOrDefault(a => a.RequestId == req.Id);
    }

    [Fact]
    public async Task Trang_chu_bao_nguoi_vua_huy_khi_yeu_cau_con_thieu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 1);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.CancelledByDonor);
        call.CancelledAt = DateTimeOffset.Now.AddMinutes(-5);
        call.CancelReason = "Traffic";
        await db.SaveChangesAsync();

        var item = await HomeItemFor(db, h, req);

        Assert.NotNull(item);
        Assert.Equal(1, item!.RecentCancellations);
    }

    [Fact]
    public async Task Trang_chu_khong_bao_khi_nguoi_khac_dang_den_da_du()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = TestDb.AddDonor(db);
        var b = TestDb.AddDonor(db, lngOffset: 0.006);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 1);
        var cancelled = TestDb.AddCall(db, req, a, CallResponseStatus.CancelledByDonor);
        cancelled.CancelledAt = DateTimeOffset.Now.AddMinutes(-5);
        TestDb.AddCall(db, req, b, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var item = await HomeItemFor(db, h, req);

        // Van hien vi co nguoi cho xac nhan, nhung khong bao "vua huy"
        Assert.NotNull(item);
        Assert.Equal(0, item!.RecentCancellations);
        Assert.Equal(1, item.AwaitingConfirmation);
    }

    [Fact]
    public async Task Trang_chu_bo_qua_luot_huy_qua_60_phut()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 1);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.CancelledByDonor);
        call.CancelledAt = DateTimeOffset.Now.AddMinutes(-90);
        await db.SaveChangesAsync();

        var item = await HomeItemFor(db, h, req);

        Assert.True(item is null || item.RecentCancellations == 0);
    }

    [Fact]
    public async Task Chi_tiet_yeu_cau_dem_nguoi_huy_tam_hoan_va_hien_ly_do_khong_lo_danh_tinh()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = TestDb.AddDonor(db);
        var b = TestDb.AddDonor(db, lngOffset: 0.006);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var cancelled = TestDb.AddCall(db, req, a, CallResponseStatus.CancelledByDonor);
        cancelled.CancelledAt = DateTimeOffset.Now.AddMinutes(-3);
        cancelled.CancelReason = "Busy";
        TestDb.AddCall(db, req, b, CallResponseStatus.HealthDeferred);
        await db.SaveChangesAsync();

        var controller = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier()))
        {
            ControllerContext = AsDispatcherOf(h)
        };
        var result = await controller.GetDetail(req.Id, default);
        var detail = Assert.IsType<RequestDetailDto>(Assert.IsType<OkObjectResult>(result.Result).Value);

        Assert.Equal(1, detail.CancelledCount);
        Assert.Equal(1, detail.HealthDeferredCount);

        var callDto = detail.Rounds.SelectMany(r => r.Calls).Single(c => c.Id == cancelled.Id);
        Assert.Equal("CancelledByDonor", callDto.Status);
        Assert.Equal("Kẹt việc đột xuất", callDto.CancelReasonText);
        Assert.NotNull(callDto.CancelledAt);
        // Da huy thi khong con can lien lac: khong tra ten / so dien thoai that
        Assert.Null(callDto.ContactName);
        Assert.Null(callDto.ContactPhone);
    }
}
