using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.CheckIn;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BloodDispatch.Tests.Offers;

// =====================================================================
// Loi o CHO GIAO NHAU giua loi goi khan, lich hen (C), nguoi tu den (D)
// va xet nghiem (B): moi phan chay dung rieng le nhung chung mot nguoi
// hien / mot yeu cau.
// =====================================================================
public class CrossFeatureTests
{
    /// <summary>Chay [other] tren mot ket noi khac ngay truoc lenh ghi dau tien.</summary>
    private sealed class RunBeforeSave(Func<Task> other) : SaveChangesInterceptor
    {
        private bool _fired;
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData e, InterceptionResult<int> r, CancellationToken ct = default)
        {
            if (!_fired) { _fired = true; await other(); }
            return r;
        }
    }

    [Fact]
    public async Task Hai_nguoi_hien_xac_nhan_cung_luc_khong_mat_don_vi()
    {
        var name = "bd-units-" + Guid.NewGuid();
        Guid h, r, a, b;
        using (var s = TestDb.Create(name))
        {
            var hos = TestDb.AddHospital(s);
            var req = TestDb.AddRequest(s, hos, unitsNeeded: 3);
            var d1 = OfferSeed.Donor(s, "A"); var d2 = OfferSeed.Donor(s, "B");
            a = TestDb.AddCall(s, req, d1, CallResponseStatus.Accepted).Id;
            b = d2.Id; h = hos.Id; r = req.Id;
            await s.SaveChangesAsync();
        }

        using (var db = TestDb.Create(name, new RunBeforeSave(async () =>
        {
            using var o = TestDb.Create(name);
            await new CheckInService(o, Qr.Service()).RecordWalkInAsync(Qr.For(b), h, r);
        })))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Services.Dispatch(db, new RecordingNotifier()).ConfirmDonationAsync(r, a));
        }

        // Don vi cua may kia con nguyen, khong bi ghi de. (InMemory khong co
        // giao dich nen khong kiem duoc phan quay lui - SQL Server quay lui ca lenh.)
        using var check = TestDb.Create(name);
        Assert.Equal(1, (await check.BloodRequests.SingleAsync()).UnitsFulfilled);
    }

    [Fact]
    public async Task Den_sau_khi_yeu_cau_du_mau_khong_ghi_hai_lan_hien()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 1, status: RequestStatus.Fulfilled);
        req.UnitsFulfilled = 1; req.ClosedAt = DateTimeOffset.Now.AddMinutes(-10);
        var d = OfferSeed.Donor(db);
        var c = TestDb.AddCall(db, req, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        await new CheckInService(db, Qr.Service()).RecordWalkInAsync(Qr.For(d.Id), h.Id, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Dispatch(db, new RecordingNotifier()).ConfirmDonationAsync(req.Id, c.Id));
        Assert.Equal(1, await db.Donations.CountAsync());
        Assert.Equal(CallResponseStatus.RequestClosed, (await db.Calls.AsNoTracking().SingleAsync()).ResponseStatus);
    }

    [Fact]
    public async Task Xac_nhan_loi_goi_khi_da_ghi_lan_hien_qua_duong_khac_thi_409()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var d = OfferSeed.Donor(db);
        var c = TestDb.AddCall(db, req, d, CallResponseStatus.Accepted);
        WholeBloodDonation.Record(db, d, h.Id, null, DateTimeOffset.Now);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Dispatch(db, new RecordingNotifier()).ConfirmDonationAsync(req.Id, c.Id));
        Assert.Equal(1, await db.Donations.CountAsync());
    }

    [Fact]
    public async Task Vua_hien_xong_khong_nhan_loi_goi_gui_truoc_do()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var req = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var d = OfferSeed.Donor(db);
        var c = TestDb.AddCall(db, req, d, CallResponseStatus.Pending);
        await db.SaveChangesAsync();
        await new CheckInService(db, Qr.Service()).RecordWalkInAsync(Qr.For(d.Id), h.Id, null);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Dispatch(db, new RecordingNotifier()).RespondAsync(c.Id, true));
        Assert.Equal(CallResponseStatus.Expired, (await db.Calls.AsNoTracking().SingleAsync()).ResponseStatus);
    }

    [Theory]
    [InlineData("deferred")]
    [InlineData("called")]
    public async Task Hoan_tat_lich_hen_kiem_dieu_kien_giong_nguoi_tu_den(string kind)
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        if (kind == "deferred") d.DeferredUntil = DateTimeOffset.Now.AddDays(30);
        else TestDb.AddCall(db, TestDb.AddRequest(db, h), d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Offers(db, new RecordingNotifier()).CompleteAsync(o.Id, h.Id, null, null));
        Assert.Empty(db.Donations);
    }

    [Fact]
    public async Task Loi_goi_o_benh_vien_khac_da_du_mau_khong_chan_tiep_nhan()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "BV khac");
        var req = TestDb.AddRequest(db, other, status: RequestStatus.Fulfilled);
        var d = OfferSeed.Donor(db);
        TestDb.AddCall(db, req, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();
        var s = await new CheckInService(db, Qr.Service()).ScanAsync(Qr.For(d.Id), h.Id);
        Assert.True(s.Donor.EligibleNow);
    }

    [Fact]
    public async Task Hai_duong_ghi_lan_hien_cung_luc_cho_mot_nguoi_chi_mot_lan()
    {
        var name = "bd-two-paths-" + Guid.NewGuid();
        Guid h, did;
        using (var s = TestDb.Create(name))
        {
            var hos = TestDb.AddHospital(s); var d = OfferSeed.Donor(s);
            h = hos.Id; did = d.Id;
            await s.SaveChangesAsync();
        }
        // Nguoi tu den dang duoc ghi thi mot may khac cung ghi lan hien
        using (var db = TestDb.Create(name, new RunBeforeSave(async () =>
        {
            using var o = TestDb.Create(name);
            var d = await o.Donors.SingleAsync();
            WholeBloodDonation.Record(o, d, h, null, DateTimeOffset.Now);
            await o.SaveChangesAsync();
        })))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new CheckInService(db, Qr.Service()).RecordWalkInAsync(Qr.For(did), h, null));
        }
        // InMemory khong quay lui phan da ghi; o day chi kiem xung dot DUOC phat hien.
    }

    // -----------------------------------------------------------------
    // Truy van phai dich duoc sang SQL Server (bo nho InMemory khong kiem).
    // Khong can may chu that: chan ket noi, tra ve ket qua rong.
    // -----------------------------------------------------------------
    private sealed class NoConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(System.Data.Common.DbConnection c,
            ConnectionEventData e, InterceptionResult r, CancellationToken ct = default) => new(InterceptionResult.Suppress());
    }
    private sealed class EmptyReader : DbCommandInterceptor
    {
        public List<string> Sql { get; } = new();
        public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand c, CommandEventData e, InterceptionResult<System.Data.Common.DbDataReader> r, CancellationToken ct = default)
        {
            Sql.Add(c.CommandText);
            return new(InterceptionResult<System.Data.Common.DbDataReader>.SuppressWithResult(new System.Data.DataTable().CreateDataReader()));
        }
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            System.Data.Common.DbCommand c, CommandEventData e, InterceptionResult<int> r, CancellationToken ct = default)
        {
            Sql.Add(c.CommandText);
            return new(InterceptionResult<int>.SuppressWithResult(0));
        }
    }

    [Fact]
    public async Task Truy_van_moi_dich_duoc_sang_sql_server()
    {
        var log = new EmptyReader();
        var opt = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=khong-ton-tai;Database=x", x => x.UseNetTopologySuite())
            .AddInterceptors(new NoConnection(), log).Options;
        using var db = new AppDbContext(opt);
        var id = Guid.NewGuid();

        await Services.Offers(TestDb.Create(), new RecordingNotifier()).InboxAsync(null);
        var offers = new OfferService(db, null!, Microsoft.Extensions.Logging.Abstractions.NullLogger<OfferService>.Instance);
        Assert.Empty(await offers.InboxAsync(id));
        Assert.Empty(await offers.InboxAsync(null));
        Assert.Null(await CheckInService.FindArrivalAsync(db, id, id));
        Assert.Empty(await WholeBloodDonation.OptionsAsync(db, id, BloodGroup.O, RhFactor.Positive, default));
        Assert.Equal(0, await OfferService.ExpireStaleAsync(db, DateTimeOffset.Now, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => new BloodTestService(db).RecordAsync(id, BloodGroup.O, RhFactor.Positive, id, null));
        Assert.Contains(log.Sql, s => s.Contains("UPDATE"));
        Assert.True(log.Sql.Count >= 8, string.Join("\n", log.Sql));
    }
}
