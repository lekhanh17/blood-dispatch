using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Tests.Calls;

// =====================================================================
// Kiem thu hoi quy: muc 6.2 doi cach luu trang thai loi goi (concurrency
// token + SaveCallStatusAsync) trong RespondAsync, ConfirmDonationAsync,
// MarkNoShowAsync. Cac luong cu phai chay y nhu truoc.
//
// Moi ca deu de yeu cau CON THIEU sau thao tac: khi du nguoi, ma nguon
// goi ExecuteUpdateAsync (huy loi goi con cho) - CSDL bo nho khong ho tro
// lenh nay, phan do chi kiem duoc tren SQL Server that.
// =====================================================================

public class StatusFlowRegressionTests
{
    [Fact]
    public async Task Tu_choi_ghi_Declined()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Pending);
        await db.SaveChangesAsync();

        await Services.Dispatch(db, new RecordingNotifier()).RespondAsync(call.Id, accept: false, donor.Id);

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.Declined, saved.ResponseStatus);
        Assert.NotNull(saved.RespondedAt);
    }

    [Fact]
    public async Task Dong_y_khi_tu_khai_khong_co_van_de_ghi_Accepted()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Pending);
        await db.SaveChangesAsync();

        var dto = await Services.Dispatch(db, new RecordingNotifier())
            .RespondAsync(call.Id, accept: true, donor.Id, Array.Empty<string>());

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.Accepted, saved.ResponseStatus);
        Assert.Equal(1, dto.TotalAccepted);
    }

    [Fact]
    public async Task Dong_y_nhung_tu_khai_co_van_de_ghi_HealthDeferred_va_tam_hoan()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Pending);
        await db.SaveChangesAsync();

        await Services.Dispatch(db, new RecordingNotifier())
            .RespondAsync(call.Id, accept: true, donor.Id, new[] { "cold-7d" });

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.HealthDeferred, saved.ResponseStatus);
        var d = await db.Donors.AsNoTracking().SingleAsync(x => x.Id == donor.Id);
        Assert.NotNull(d.DeferredUntil);
        Assert.True(d.DeferredUntil > DateTimeOffset.Now.AddDays(6));
    }

    [Fact]
    public async Task Xac_nhan_Da_hien_cong_don_vi_tao_ban_ghi_hien_va_bat_dau_tinh_84_ngay()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var dto = await Services.Dispatch(db, new RecordingNotifier())
            .ConfirmDonationAsync(req.Id, call.Id);

        Assert.Equal(1, dto.UnitsFulfilled);
        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.Donated, saved.ResponseStatus);
        Assert.Equal(1, await db.Donations.CountAsync(x => x.DonorId == donor.Id));
        var d = await db.Donors.AsNoTracking().SingleAsync(x => x.Id == donor.Id);
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today), d.LastDonationDate);
    }

    [Fact]
    public async Task Danh_dau_Khong_den_ghi_NoShow()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        await Services.Dispatch(db, new RecordingNotifier()).MarkNoShowAsync(req.Id, call.Id);

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.NoShow, saved.ResponseStatus);
    }

    [Fact]
    public async Task Khong_xac_nhan_Da_hien_duoc_cho_nguoi_da_bao_huy()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.CancelledByDonor);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Dispatch(db, new RecordingNotifier()).ConfirmDonationAsync(req.Id, call.Id));
    }
}
