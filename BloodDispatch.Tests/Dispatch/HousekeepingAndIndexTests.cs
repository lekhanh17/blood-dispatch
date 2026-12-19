using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Tests.Dispatch;

// =====================================================================
// Muc 6.1 - giu dung bat bien "moi nguoi toi da mot loi goi song":
//   - Cau hinh chi muc UX_Calls_Donor_Live trong mo hinh EF
//   - Tac vu nen dong loi goi treo cua yeu cau da dong
// =====================================================================

public class HousekeepingAndIndexTests
{
    [Fact]
    public void Chi_muc_duy_nhat_co_loc_dung_gia_tri_enum()
    {
        using var db = TestDb.Create();
        var entity = db.Model.FindEntityType(typeof(Call))!;
        var index = Assert.Single(entity.GetIndexes(), i => i.GetDatabaseName() == "UX_Calls_Donor_Live");

        Assert.True(index.IsUnique);
        Assert.Equal(new[] { nameof(Call.DonorId) }, index.Properties.Select(p => p.Name));
        Assert.Equal("[ResponseStatus] IN (1, 2)", index.GetFilter());

        // Bo loc viet cung so 1 va 2: doi enum ma quen sua chi muc thi test nay do
        Assert.Equal(1, (int)CallResponseStatus.Pending);
        Assert.Equal(2, (int)CallResponseStatus.Accepted);
    }

    [Fact]
    public void ResponseStatus_la_concurrency_token()
    {
        using var db = TestDb.Create();
        var prop = db.Model.FindEntityType(typeof(Call))!.FindProperty(nameof(Call.ResponseStatus))!;
        Assert.True(prop.IsConcurrencyToken);
    }

    [Fact]
    public async Task Quet_dong_dung_cac_loi_goi_treo_va_giu_nguyen_loi_goi_con_song()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var now = DateTimeOffset.Now;

        var open = TestDb.AddRequest(db, h);
        var failed = TestDb.AddRequest(db, h, status: RequestStatus.Failed);
        var cancelled = TestDb.AddRequest(db, h, status: RequestStatus.Cancelled);
        var fullOld = TestDb.AddRequest(db, h, status: RequestStatus.Fulfilled);
        fullOld.ClosedAt = now.AddHours(-7);
        var fullNew = TestDb.AddRequest(db, h, status: RequestStatus.Fulfilled);
        fullNew.ClosedAt = now.AddHours(-1);

        Call Make(BloodRequest r, CallResponseStatus s) => TestDb.AddCall(db, r, TestDb.AddDonor(db), s);

        var pendingExpired = Make(open, CallResponseStatus.Pending);
        pendingExpired.ExpiresAt = now.AddMinutes(-1);
        var pendingLive = Make(open, CallResponseStatus.Pending);
        var pendingOnFailed = Make(failed, CallResponseStatus.Pending);
        var acceptedOpen = Make(open, CallResponseStatus.Accepted);
        var acceptedFailed = Make(failed, CallResponseStatus.Accepted);
        var acceptedCancelled = Make(cancelled, CallResponseStatus.Accepted);
        var acceptedFullOld = Make(fullOld, CallResponseStatus.Accepted);
        var acceptedFullNew = Make(fullNew, CallResponseStatus.Accepted);
        var donated = Make(failed, CallResponseStatus.Donated);
        await db.SaveChangesAsync();

        var result = await CallHousekeeping.SweepAsync(db, now);

        Assert.Equal(2, result.ExpiredPending);
        Assert.Equal(3, result.ClosedAccepted);

        async Task<CallResponseStatus> StatusOf(Call c) =>
            (await db.Calls.AsNoTracking().SingleAsync(x => x.Id == c.Id)).ResponseStatus;

        Assert.Equal(CallResponseStatus.Expired, await StatusOf(pendingExpired));
        Assert.Equal(CallResponseStatus.Pending, await StatusOf(pendingLive));
        Assert.Equal(CallResponseStatus.Expired, await StatusOf(pendingOnFailed));
        Assert.Equal(CallResponseStatus.Accepted, await StatusOf(acceptedOpen));
        Assert.Equal(CallResponseStatus.RequestClosed, await StatusOf(acceptedFailed));
        Assert.Equal(CallResponseStatus.RequestClosed, await StatusOf(acceptedCancelled));
        Assert.Equal(CallResponseStatus.RequestClosed, await StatusOf(acceptedFullOld));
        Assert.Equal(CallResponseStatus.Accepted, await StatusOf(acceptedFullNew));   // con trong 6 gio
        Assert.Equal(CallResponseStatus.Donated, await StatusOf(donated));
    }

    [Fact]
    public async Task Quet_lan_hai_khong_con_gi_de_dong()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var failed = TestDb.AddRequest(db, h, status: RequestStatus.Failed);
        TestDb.AddCall(db, failed, TestDb.AddDonor(db), CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        await CallHousekeeping.SweepAsync(db, DateTimeOffset.Now);
        var second = await CallHousekeeping.SweepAsync(db, DateTimeOffset.Now);

        Assert.Equal(new CallHousekeeping.Result(0, 0), second);
    }

    /// <summary>
    /// Ngay truoc khi tac vu nen ghi, mot "request khac" doi trang thai loi
    /// goi (nguoi hien bam Tu choi) - mo phong dung khoanh khac tranh chap.
    /// </summary>
    private sealed class DeclineJustBeforeSave : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        private readonly string _db;
        private readonly Guid _callId;
        public bool Fired;
        public DeclineJustBeforeSave(string db, Guid callId) { _db = db; _callId = callId; }

        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken ct = default)
        {
            if (!Fired)
            {
                Fired = true;
                using var other = TestDb.Create(_db);
                var c = await other.Calls.FirstAsync(x => x.Id == _callId, ct);
                c.ResponseStatus = CallResponseStatus.Declined;
                await other.SaveChangesAsync(ct);
            }
            return result;
        }
    }

    [Fact]
    public async Task Quet_trung_luc_nguoi_hien_vua_tra_loi_thi_bo_qua_khong_ghi_de()
    {
        var name = "bd-sweep-race-" + Guid.NewGuid();
        Guid callId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            var req = TestDb.AddRequest(seed, h);
            var c = TestDb.AddCall(seed, req, TestDb.AddDonor(seed), CallResponseStatus.Pending);
            c.ExpiresAt = DateTimeOffset.Now.AddSeconds(-5);
            await seed.SaveChangesAsync();
            callId = c.Id;
        }

        var race = new DeclineJustBeforeSave(name, callId);
        using var sweepCtx = TestDb.Create(name, race);

        var result = await CallHousekeeping.SweepAsync(sweepCtx, DateTimeOffset.Now);

        Assert.True(race.Fired);                                   // da that su tranh chap
        Assert.Equal(new CallHousekeeping.Result(0, 0), result);   // bo qua, khong nem loi
        Assert.Empty(sweepCtx.ChangeTracker.Entries());            // khong de doi tuong cu lai

        using var check = TestDb.Create(name);
        Assert.Equal(CallResponseStatus.Declined,
            (await check.Calls.AsNoTracking().SingleAsync(c => c.Id == callId)).ResponseStatus);
    }
}
