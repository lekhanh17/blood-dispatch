using System.Security.Claims;
using System.Text.Json;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Tests.Calls;

// =====================================================================
// Muc 6.2 - tang HTTP: ma tra ve, kiem tra dau vao, danh tinh tu token.
// =====================================================================

public class CallsControllerCancelTests
{
    private static CallsController ControllerFor(AppDbContext db, Donor? asDonor, RecordingNotifier notifier)
    {
        var claims = asDonor is null
            ? Array.Empty<Claim>()
            : new[] { new Claim(ClaimTypes.NameIdentifier, asDonor.UserId.ToString()) };

        return new CallsController(db, Services.Dispatch(db, notifier))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
                }
            }
        };
    }

    /// <summary>Doc danh sach doi tuong vo danh tra ve thanh JSON de kiem tra truong.</summary>
    private static List<JsonElement> AsJsonList(object? value)
        => JsonSerializer.Deserialize<List<JsonElement>>(JsonSerializer.Serialize(value))!;

    [Fact]
    public async Task Active_chi_tra_loi_goi_da_nhan_cua_chinh_minh_o_yeu_cau_con_mo()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var other = TestDb.AddDonor(db, lngOffset: 0.009);

        var openReq = TestDb.AddRequest(db, h);
        var closedReq = TestDb.AddRequest(db, h, status: RequestStatus.Fulfilled);
        var pendingReq = TestDb.AddRequest(db, h);

        var mine = TestDb.AddCall(db, openReq, me, CallResponseStatus.Accepted);
        TestDb.AddCall(db, closedReq, me, CallResponseStatus.Accepted);       // yeu cau da du mau
        TestDb.AddCall(db, pendingReq, me, CallResponseStatus.Pending);        // chua nhan loi
        TestDb.AddCall(db, openReq, other, CallResponseStatus.Accepted);       // cua nguoi khac
        await db.SaveChangesAsync();

        var result = await ControllerFor(db, me, new RecordingNotifier()).GetActive(default);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var list = AsJsonList(ok.Value);
        var only = Assert.Single(list);
        Assert.Equal(mine.Id, only.GetProperty("Id").GetGuid());
        Assert.Equal(h.Name, only.GetProperty("HospitalName").GetString());
        // Toa do benh vien de mo man chi duong: Y la vi do, X la kinh do
        Assert.Equal(h.Location.Y, only.GetProperty("HospitalLatitude").GetDouble(), 6);
        Assert.Equal(h.Location.X, only.GetProperty("HospitalLongitude").GetDouble(), 6);
    }

    [Fact]
    public async Task Cancel_thieu_hoac_sai_ly_do_tra_400_va_khong_doi_gi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h);
        var call = TestDb.AddCall(db, req, me, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var controller = ControllerFor(db, me, new RecordingNotifier());

        foreach (var reason in new string?[] { null, "", "Sick" })
        {
            var result = await controller.Cancel(call.Id, new CancelCallRequestDto { Reason = reason }, default);
            Assert.IsType<BadRequestObjectResult>(result.Result);
        }

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.Accepted, saved.ResponseStatus);
    }

    [Fact]
    public async Task Cancel_hop_le_tra_200_kem_tien_do_yeu_cau()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 3);
        var call = TestDb.AddCall(db, req, me, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var result = await ControllerFor(db, me, new RecordingNotifier())
            .Cancel(call.Id, new CancelCallRequestDto { Reason = "Unwell" }, default);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<BloodRequestDto>(ok.Value);
        Assert.Equal(req.Id, dto.Id);
        Assert.Equal(0, dto.TotalAccepted);   // nguoi vua huy khong con tinh la da nhan
    }

    [Fact]
    public async Task Cancel_loi_goi_cua_nguoi_khac_tra_404()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var owner = TestDb.AddDonor(db);
        var me = TestDb.AddDonor(db, lngOffset: 0.009);
        var req = TestDb.AddRequest(db, h);
        var call = TestDb.AddCall(db, req, owner, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var result = await ControllerFor(db, me, new RecordingNotifier())
            .Cancel(call.Id, new CancelCallRequestDto { Reason = "Busy" }, default);

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task Cancel_loi_goi_da_xac_nhan_da_hien_tra_409()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h);
        var call = TestDb.AddCall(db, req, me, CallResponseStatus.Donated);
        await db.SaveChangesAsync();

        var result = await ControllerFor(db, me, new RecordingNotifier())
            .Cancel(call.Id, new CancelCallRequestDto { Reason = "Busy" }, default);

        Assert.IsType<ConflictObjectResult>(result.Result);
    }

    [Fact]
    public async Task Tai_khoan_chua_co_ho_so_nguoi_hien_tra_404()
    {
        using var db = TestDb.Create();

        var result = await ControllerFor(db, asDonor: null, new RecordingNotifier())
            .Cancel(Guid.NewGuid(), new CancelCallRequestDto { Reason = "Busy" }, default);

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public void Danh_sach_ly_do_tra_du_ma_va_chu()
    {
        using var db = TestDb.Create();
        var result = ControllerFor(db, null, new RecordingNotifier()).GetCancelReasons();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var list = Assert.IsType<List<CancelReasonDto>>(ok.Value);
        Assert.Equal(4, list.Count);
        Assert.All(list, r =>
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Code));
            Assert.False(string.IsNullOrWhiteSpace(r.Text));
        });
    }
}
