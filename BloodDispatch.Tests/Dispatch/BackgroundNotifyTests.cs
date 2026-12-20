using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.Routing;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Tests.Dispatch;

// =====================================================================
// Thong bao chay NEN (commit bdc5377 cua Khanh) khi da gop voi cac muc
// 6.1 / 6.2 / 6.6:
//   - ung dung bo cuoc sau khi giai xong thi van ghi tron ven dot goi;
//   - viec gui dung scope rieng, khong phu thuoc DbContext cua request;
//   - Firebase loi khong lam hong dieu phoi hay viec nguoi hien huy.
// =====================================================================

/// <summary>Nguon thoi gian di chuyen huy token cua nguoi goi ngay sau khi tra ket qua.</summary>
internal sealed class CancelAfterTravel(CancellationTokenSource cts, int? minutes = null) : ITravelTimeProvider
{
    public async Task<TravelEstimate> EstimateAsync(
        GeoPoint origin, IReadOnlyList<TravelLeg> legs, DateTimeOffset at, CancellationToken ct = default)
    {
        var r = await StraightLineTravelTimeProvider.Instance.EstimateAsync(origin, legs, at, ct);
        cts.Cancel();   // ung dung het thoi gian cho dung luc bo giai bat dau chay
        return minutes is { } m
            ? r with { Minutes = legs.ToDictionary(l => l.Id, _ => m) }
            : r;
    }
}

public class BackgroundNotifyTests
{
    [Fact]
    public async Task Ung_dung_bo_cuoc_sau_khi_giai_van_ghi_du_dot_goi_va_van_gui_thong_bao()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        TestDb.AddDonors(db, 8);
        await db.SaveChangesAsync();

        using var cts = new CancellationTokenSource();
        var notifier = new RecordingNotifier();
        var svc = Services.Dispatch(db, notifier, travel: new CancelAfterTravel(cts));

        var res = await svc.DispatchAsync(r.Id, cts.Token);

        Assert.True(cts.IsCancellationRequested);
        Assert.True(res.IsFeasible, res.Message);
        Assert.Equal(1, await db.CallRounds.CountAsync(x => x.BloodRequestId == r.Id));
        Assert.Equal(res.SelectedCount, await db.Calls.CountAsync(c => c.CallRoundId == res.CallRoundId));

        await notifier.SettleAsync();
        var batch = Assert.Single(notifier.CallBatches);
        Assert.Equal(res.SelectedCount, batch.CallCount);
    }

    [Fact]
    public async Task Gui_thong_bao_trong_scope_rieng_ke_ca_khi_DbContext_cua_request_da_huy()
    {
        var name = "bd-bg-" + Guid.NewGuid();
        Guid requestId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            requestId = TestDb.AddRequest(seed, h).Id;
            TestDb.AddDonors(seed, 8);
            await seed.SaveChangesAsync();
        }

        var notifier = new RecordingNotifier();
        Api.Dtos.DispatchResponseDto res;
        using (var db = TestDb.Create(name))
            res = await Services.Dispatch(db, notifier).DispatchAsync(requestId);
        // DbContext cua "request" da Dispose o day

        await notifier.SettleAsync();
        var batch = Assert.Single(notifier.CallBatches);
        Assert.Equal(requestId, batch.RequestId);
        Assert.Equal(res.SelectedCount, batch.CallCount);
    }

    [Fact]
    public async Task Huy_ngay_truoc_khi_ghi_van_ghi_du_bang_token_rieng()
    {
        // InMemory bo qua giao dich nen chi kiem tra duoc cac cau truy van /
        // SaveChanges trong buoc ghi; SQL Server that con kiem ca BeginTransaction.
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        var donors = TestDb.AddDonors(db, 8);
        // Mot loi goi Pending het han cua nguoi se duoc goi -> buoc ghi phai
        // dong no truoc (truy van + SaveChanges rieng trong giao dich)
        var oldReq = TestDb.AddRequest(db, TestDb.AddHospital(db, "Benh vien cu"));
        var stale = TestDb.AddCall(db, oldReq, donors[0], CallResponseStatus.Pending);
        stale.ExpiresAt = DateTimeOffset.Now.AddMinutes(-5);
        await db.SaveChangesAsync();

        using var cts = new CancellationTokenSource();
        var notifier = new RecordingNotifier();
        var res = await Services.Dispatch(db, notifier, Services.Pin(donors[0].Id), new CancelAfterTravel(cts))
            .DispatchAsync(r.Id, cts.Token);

        Assert.True(res.IsFeasible, res.Message);
        Assert.Contains(res.Selected, s => s.DonorId == donors[0].Id);
        var old = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == stale.Id);
        Assert.Equal(CallResponseStatus.Expired, old.ResponseStatus);
    }

    [Fact]
    public async Task Khong_kha_thi_ma_ung_dung_bo_cuoc_van_luu_bac_leo_thang()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        TestDb.AddDonors(db, 3);
        await db.SaveChangesAsync();

        using var cts = new CancellationTokenSource();
        // Ai cung mat 10 tieng -> khong kip o moi bac. Sau khi LUU, viec tim
        // kho benh vien khac (chi de tra loi) duoc phep dung lai vi ung dung
        // da bo cuoc - mien la bac leo thang da duoc luu.
        try
        {
            var res = await Services.Dispatch(db, new RecordingNotifier(), travel: new CancelAfterTravel(cts, 600))
                .DispatchAsync(r.Id, cts.Token);
            Assert.False(res.IsFeasible);
        }
        catch (OperationCanceledException)
        {
        }

        var saved = await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(4, saved.EscalationLevel);   // da thu het 4 bac
    }

    [Fact]
    public async Task Firebase_loi_khong_lam_hong_dieu_phoi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        TestDb.AddDonors(db, 8);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier { Fail = true };
        var svc = Services.Dispatch(db, notifier);

        var res = await svc.DispatchAsync(r.Id);
        await svc.BackgroundWork;   // loi chi ghi log, khong nem ra

        Assert.True(res.IsFeasible, res.Message);
        Assert.True(svc.BackgroundWork.IsCompletedSuccessfully);
        Assert.Equal(1, await db.CallRounds.CountAsync(x => x.BloodRequestId == r.Id));
    }

    [Fact]
    public async Task Firebase_loi_khong_lam_hong_viec_nguoi_hien_huy()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donor = TestDb.AddDonor(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var call = TestDb.AddCall(db, req, donor, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var notifier = new RecordingNotifier { Fail = true };
        var svc = Services.Dispatch(db, notifier);

        await svc.CancelByDonorAsync(call.Id, donor.Id, "Busy");
        await svc.BackgroundWork;

        var saved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == call.Id);
        Assert.Equal(CallResponseStatus.CancelledByDonor, saved.ResponseStatus);
        Assert.True(svc.BackgroundWork.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Hai_viec_nen_lien_tiep_deu_duoc_cho()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = TestDb.AddDonor(db);
        var b = TestDb.AddDonor(db, lngOffset: 0.002);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 3);
        var callA = TestDb.AddCall(db, req, a, CallResponseStatus.Accepted);
        var callB = TestDb.AddCall(db, req, b, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        // Lan bao dau cham hon lan sau: BackgroundWork phai cho CA HAI
        var notifier = new RecordingNotifier { FirstCallDelay = TimeSpan.FromMilliseconds(400) };
        var svc = Services.Dispatch(db, notifier);

        await svc.CancelByDonorAsync(callA.Id, a.Id, "Busy");
        await svc.CancelByDonorAsync(callB.Id, b.Id, "Other");

        await notifier.SettleAsync();
        Assert.Equal(2, notifier.DispatcherMessages.Count);
    }
}
