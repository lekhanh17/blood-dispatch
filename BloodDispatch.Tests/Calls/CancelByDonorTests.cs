using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Tests.Calls;

// =====================================================================
// Muc 6.2 - nguoi hien tu huy sau khi da nhan loi (DispatchService).
// =====================================================================

public class CancelByDonorTests
{
    [Fact]
    public async Task Huy_loi_goi_dang_den_ghi_trang_thai_ly_do_va_bao_dieu_phoi_vien()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier();
        var before = DateTimeOffset.Now;

        await Services.Dispatch(db, notifier).CancelByDonorAsync(call.Id, donor.Id, "traffic");

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.CancelledByDonor, saved.ResponseStatus);
        Assert.Equal("Traffic", saved.CancelReason);           // da chuan hoa
        Assert.NotNull(saved.CancelledAt);
        Assert.True(saved.CancelledAt >= before);
        Assert.NotNull(saved.RespondedAt);                     // luc nhan loi van giu nguyen

        await notifier.SettleAsync();
        var msg = Assert.Single(notifier.DispatcherMessages);
        Assert.Equal(req.Id, msg.RequestId);
        Assert.Contains("Không kịp đến", msg.Body);
        Assert.Contains("Còn thiếu 2 đơn vị", msg.Body);
        Assert.DoesNotContain(donor.Id.ToString(), msg.Body);  // khong lo ma day du
    }

    [Fact]
    public async Task Huy_khi_van_con_nguoi_khac_dang_den_du_so_thi_bao_la_van_du()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = TestDb.AddDonor(db);
        var b = TestDb.AddDonor(db, lngOffset: 0.006);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 1);
        var callA = TestDb.AddCall(db, req, a, CallResponseStatus.Accepted);
        TestDb.AddCall(db, req, b, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier();
        await Services.Dispatch(db, notifier).CancelByDonorAsync(callA.Id, a.Id, "Busy");

        await notifier.SettleAsync();
        var msg = Assert.Single(notifier.DispatcherMessages);
        Assert.Contains("vẫn đủ", msg.Body);
    }

    [Fact]
    public async Task Nguoi_khac_khong_huy_duoc_loi_goi_va_khong_biet_loi_goi_ton_tai()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var owner = TestDb.AddDonor(db);
        var stranger = TestDb.AddDonor(db, lngOffset: 0.007);
        var req = TestDb.AddRequest(db, h);
        var call = TestDb.AddCall(db, req, owner, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier();
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            Services.Dispatch(db, notifier).CancelByDonorAsync(call.Id, stranger.Id, "Busy"));

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.Accepted, saved.ResponseStatus);
        await notifier.SettleAsync();
        Assert.Empty(notifier.DispatcherMessages);
    }

    [Theory]
    [InlineData(CallResponseStatus.Pending)]
    [InlineData(CallResponseStatus.Donated)]
    [InlineData(CallResponseStatus.NoShow)]
    [InlineData(CallResponseStatus.Declined)]
    [InlineData(CallResponseStatus.Expired)]
    [InlineData(CallResponseStatus.HealthDeferred)]
    [InlineData(CallResponseStatus.CancelledByDonor)]
    public async Task Chi_huy_duoc_khi_dang_o_trang_thai_da_nhan_loi(CallResponseStatus status)
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h);
        var call = TestDb.AddCall(db, req, donor, status);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Dispatch(db, notifier).CancelByDonorAsync(call.Id, donor.Id, "Busy"));

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(status, saved.ResponseStatus);
        await notifier.SettleAsync();
        Assert.Empty(notifier.DispatcherMessages);
    }

    [Fact]
    public async Task Ly_do_khong_hop_le_bi_tu_choi_truoc_khi_doc_CSDL()
    {
        using var db = TestDb.Create();
        var notifier = new RecordingNotifier();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Services.Dispatch(db, notifier).CancelByDonorAsync(Guid.NewGuid(), Guid.NewGuid(), "Sick"));
    }

    [Fact]
    public async Task Loi_goi_khong_ton_tai_tra_khong_tim_thay()
    {
        using var db = TestDb.Create();
        var notifier = new RecordingNotifier();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            Services.Dispatch(db, notifier).CancelByDonorAsync(Guid.NewGuid(), Guid.NewGuid(), "Busy"));
    }

    [Theory]
    [InlineData(RequestStatus.Fulfilled)]
    [InlineData(RequestStatus.Failed)]
    public async Task Yeu_cau_da_dong_van_huy_duoc_nhung_khong_bao_dieu_phoi_vien(RequestStatus status)
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, status: status);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier();
        await Services.Dispatch(db, notifier).CancelByDonorAsync(call.Id, donor.Id, "Other");

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.CancelledByDonor, saved.ResponseStatus);
        await notifier.SettleAsync();
        Assert.Empty(notifier.DispatcherMessages);
    }

    // -----------------------------------------------------------------
    // Hanh vi quan trong nhat: huy xong thi so con thieu tang lai, dot goi
    // tiep theo goi nguoi bu - nhung KHONG goi lai chinh nguoi vua huy.
    // -----------------------------------------------------------------
    [Fact]
    public async Task Sau_khi_huy_dot_goi_tiep_theo_goi_nguoi_bu_va_khong_goi_lai_nguoi_da_huy()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = TestDb.AddDonor(db, lngOffset: 0.004);
        // Bo giai can tong xac suat nhan loi >= alpha x so don vi (Urgent:
        // alpha = 1,8), mot nguoi khong du - them nhom nguoi du dieu kien.
        var others = Enumerable.Range(1, 8)
            .Select(i => TestDb.AddDonor(db, lngOffset: 0.004 + i * 0.001))
            .ToList();
        var req = TestDb.AddRequest(db, h, unitsNeeded: 1);
        var callA = TestDb.AddCall(db, req, a, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier();
        var svc = Services.Dispatch(db, notifier);

        // Truoc khi huy: da co nguoi dang den du so -> khong goi them ai.
        var first = await svc.DispatchAsync(req.Id);
        Assert.Null(first.CallRoundId);
        await notifier.SettleAsync();
        Assert.Empty(notifier.CallBatches);

        await svc.CancelByDonorAsync(callA.Id, a.Id, "Busy");

        var second = await svc.DispatchAsync(req.Id);
        Assert.True(second.IsFeasible, second.Message + " / " + second.SolverStatus);
        Assert.NotNull(second.CallRoundId);
        Assert.NotEmpty(second.Selected);
        Assert.DoesNotContain(second.Selected, s => s.DonorId == a.Id);
        Assert.All(second.Selected, s => Assert.Contains(others, o => o.Id == s.DonorId));
        await notifier.SettleAsync();
        Assert.Single(notifier.CallBatches);
        Assert.Equal(2, await db.CallRounds.CountAsync(r => r.BloodRequestId == req.Id));
    }
}

// =====================================================================
// Hai thao tac cung luc tren mot loi goi: ResponseStatus la concurrency
// token, thao tac ghi sau phai that bai ro rang (409), khong ghi de.
// =====================================================================

public class CallStatusConcurrencyTests
{
    [Fact]
    public async Task Huy_dung_luc_dieu_phoi_vien_vua_xac_nhan_Da_hien_bi_tu_choi_va_giu_ket_qua_Da_hien()
    {
        var name = "bd-race-" + Guid.NewGuid();
        Guid callId, donorId;

        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            var donor = TestDb.AddDonor(seed);
            var req = TestDb.AddRequest(seed, h);
            var call = TestDb.AddCall(seed, req, donor, CallResponseStatus.Accepted);
            await seed.SaveChangesAsync();
            callId = call.Id;
            donorId = donor.Id;
        }

        // Request cua nguoi hien da doc loi goi (dang Accepted) vao bo nho...
        using var donorCtx = TestDb.Create(name);
        await donorCtx.Calls.FirstAsync(c => c.Id == callId);

        // ...dung luc do request cua dieu phoi vien ghi Da hien.
        using (var dispatcherCtx = TestDb.Create(name))
        {
            var c = await dispatcherCtx.Calls.FirstAsync(x => x.Id == callId);
            c.ResponseStatus = CallResponseStatus.Donated;
            await dispatcherCtx.SaveChangesAsync();
        }

        var notifier = new RecordingNotifier();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Dispatch(donorCtx, notifier).CancelByDonorAsync(callId, donorId, "Busy"));
        Assert.Contains("vừa được cập nhật", ex.Message);
        await notifier.SettleAsync();
        Assert.Empty(notifier.DispatcherMessages);

        using var check = TestDb.Create(name);
        var saved = await check.Calls.AsNoTracking().SingleAsync(c => c.Id == callId);
        Assert.Equal(CallResponseStatus.Donated, saved.ResponseStatus);
        Assert.Null(saved.CancelReason);
    }
}
