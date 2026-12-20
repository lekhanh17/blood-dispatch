using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BloodDispatch.Tests.Arrival;

// =====================================================================
// Muc 6.9 - phieu khai truoc va gio den du kien o tang dich vu.
// =====================================================================

public class ArrivalPrepServiceTests
{
    internal static ArrivalPrepService Prep(AppDbContext db, RecordingNotifier n)
        => new(db, n, NullLogger<ArrivalPrepService>.Instance);

    private static PreScreeningSubmitDto Submit(Dictionary<string, List<string>> answers, bool consent = true)
        => new() { Answers = answers, Consent = consent };

    private static Dictionary<string, List<string>> Flagged()
    {
        var a = PreScreeningFormTests.AllGood();
        a[PreScreeningForm.FeelNowId] = new() { "unwell" };
        return a;
    }

    /// <summary>Mot loi goi dang "Da nhan loi" cua mot nguoi hien.</summary>
    private static (AppDbContext Db, Donor Donor, BloodRequest Req, Call Call) Accepted(string? name = null)
    {
        var db = name is null ? TestDb.Create() : TestDb.Create(name);
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        db.SaveChanges();
        return (db, d, r, c);
    }

    // ---------------------------------------------------------------
    // Phieu khai truoc
    // ---------------------------------------------------------------

    [Fact]
    public async Task Gui_phieu_binh_thuong_luu_lai_va_khong_bao_dieu_phoi()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;
        var n = new RecordingNotifier();

        var res = await Prep(db, n).SubmitPreScreeningAsync(c.Id, d.Id, Submit(PreScreeningFormTests.AllGood()));

        Assert.False(res.Flagged);
        Assert.Empty(n.DispatcherMessages);

        var row = await db.PreScreenings.AsNoTracking().SingleAsync();
        Assert.Equal(c.Id, row.CallId);
        Assert.False(row.Flagged);
        Assert.Equal(PreScreeningForm.Version, row.FormVersion);
        Assert.Equal(row.SubmittedAt, row.ConsentedAt);
        Assert.Contains("\"none\"", row.AnswersJson);
    }

    [Fact]
    public async Task Khong_tich_dong_y_thi_tu_choi_va_khong_luu_gi()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Prep(db, new RecordingNotifier()).SubmitPreScreeningAsync(
                c.Id, d.Id, Submit(PreScreeningFormTests.AllGood(), consent: false)));

        Assert.Empty(db.PreScreenings);
    }

    [Fact]
    public async Task Phieu_thieu_cau_thi_tu_choi()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;
        var a = PreScreeningFormTests.AllGood();
        a.Remove(PreScreeningForm.SymptomsId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Prep(db, new RecordingNotifier()).SubmitPreScreeningAsync(c.Id, d.Id, Submit(a)));
        Assert.Empty(db.PreScreenings);
    }

    [Fact]
    public async Task Khong_gui_duoc_phieu_cho_loi_goi_cua_nguoi_khac()
    {
        var (db, _, _, c) = Accepted();
        using var _db = db;
        var stranger = TestDb.AddDonor(db, lngOffset: 0.02);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            Prep(db, new RecordingNotifier()).SubmitPreScreeningAsync(
                c.Id, stranger.Id, Submit(PreScreeningFormTests.AllGood())));
        Assert.Empty(db.PreScreenings);
    }

    [Theory]
    [InlineData(CallResponseStatus.Pending)]
    [InlineData(CallResponseStatus.Donated)]
    [InlineData(CallResponseStatus.CancelledByDonor)]
    [InlineData(CallResponseStatus.RequestClosed)]
    public async Task Loi_goi_khong_con_dang_den_thi_tu_choi(CallResponseStatus status)
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h);
        var c = TestDb.AddCall(db, r, d, status);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Prep(db, new RecordingNotifier()).SubmitPreScreeningAsync(
                c.Id, d.Id, Submit(PreScreeningFormTests.AllGood())));
    }

    [Fact]
    public async Task Yeu_cau_da_dong_thi_tu_choi_du_loi_goi_con_ghi_da_nhan()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h, status: RequestStatus.Fulfilled);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Prep(db, new RecordingNotifier()).SubmitPreScreeningAsync(
                c.Id, d.Id, Submit(PreScreeningFormTests.AllGood())));
    }

    [Fact]
    public async Task Phieu_can_luu_y_bao_dieu_phoi_vien_mot_lan()
    {
        var (db, d, r, c) = Accepted();
        using var _db = db;
        var n = new RecordingNotifier();
        var prep = Prep(db, n);

        var res = await prep.SubmitPreScreeningAsync(c.Id, d.Id, Submit(Flagged()));
        Assert.True(res.Flagged);
        var msg = Assert.Single(n.DispatcherMessages);
        Assert.Equal(r.Id, msg.RequestId);
        Assert.Contains("không đạt khám", msg.Title);
        // Khong lo chi tiet suc khoe trong thong bao day
        Assert.DoesNotContain("Không khỏe", msg.Body);

        // Sua lai van con can luu y: khong bao them lan nua
        var again = Flagged();
        again[PreScreeningForm.HeavyActivityId] = new() { "yes" };
        await prep.SubmitPreScreeningAsync(c.Id, d.Id, Submit(again));
        Assert.Single(n.DispatcherMessages);
    }

    [Fact]
    public async Task Tu_binh_thuong_chuyen_sang_can_luu_y_thi_moi_bao()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;
        var n = new RecordingNotifier();
        var prep = Prep(db, n);

        await prep.SubmitPreScreeningAsync(c.Id, d.Id, Submit(PreScreeningFormTests.AllGood()));
        Assert.Empty(n.DispatcherMessages);

        await prep.SubmitPreScreeningAsync(c.Id, d.Id, Submit(Flagged()));
        Assert.Single(n.DispatcherMessages);

        var row = await db.PreScreenings.AsNoTracking().SingleAsync();
        Assert.True(row.Flagged);
    }

    [Fact]
    public async Task Gui_lai_ghi_de_cau_tra_loi_va_cap_nhat_thoi_gian()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;
        var prep = Prep(db, new RecordingNotifier());

        await prep.SubmitPreScreeningAsync(c.Id, d.Id, Submit(Flagged()));
        var first = (await db.PreScreenings.AsNoTracking().SingleAsync()).SubmittedAt;
        await Task.Delay(20);

        await prep.SubmitPreScreeningAsync(c.Id, d.Id, Submit(PreScreeningFormTests.AllGood()));

        var row = await db.PreScreenings.AsNoTracking().SingleAsync();
        Assert.False(row.Flagged);
        Assert.True(row.SubmittedAt > first);
        Assert.DoesNotContain("unwell", row.AnswersJson);
    }

    [Fact]
    public async Task Doc_lai_phieu_cua_minh()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;
        var prep = Prep(db, new RecordingNotifier());

        Assert.Null(await prep.GetMineAsync(c.Id, d.Id));

        await prep.SubmitPreScreeningAsync(c.Id, d.Id, Submit(Flagged()));
        var mine = await prep.GetMineAsync(c.Id, d.Id);

        Assert.NotNull(mine);
        Assert.Equal(new List<string> { "unwell" }, mine!.Answers[PreScreeningForm.FeelNowId]);
    }

    [Fact]
    public async Task Khong_doc_duoc_phieu_cua_nguoi_khac()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;
        var stranger = TestDb.AddDonor(db, lngOffset: 0.02);
        await db.SaveChangesAsync();
        await Prep(db, new RecordingNotifier()).SubmitPreScreeningAsync(c.Id, d.Id, Submit(Flagged()));

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            Prep(db, new RecordingNotifier()).GetMineAsync(c.Id, stranger.Id));
    }

    // ---------------------------------------------------------------
    // Gio den du kien
    // ---------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(241)]
    public async Task So_phut_ngoai_khoang_bi_tu_choi(int minutes)
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Prep(db, new RecordingNotifier()).SetEtaAsync(c.Id, d.Id, minutes));
        Assert.Null((await db.Calls.AsNoTracking().SingleAsync()).EtaAt);
    }

    [Fact]
    public async Task Bao_gio_den_luu_lai_va_khong_bao_khi_kip_han()
    {
        var (db, d, _, c) = Accepted();
        using var _db = db;
        var n = new RecordingNotifier();
        var before = DateTimeOffset.Now;

        var res = await Prep(db, n).SetEtaAsync(c.Id, d.Id, 30);

        Assert.False(res.AfterDeadline);
        Assert.Empty(n.DispatcherMessages);
        var saved = (await db.Calls.AsNoTracking().SingleAsync()).EtaAt!.Value;
        Assert.InRange(saved, before.AddMinutes(30), DateTimeOffset.Now.AddMinutes(30));
        Assert.Equal(res.EtaAt, saved);
        // Khong doi trang thai loi goi
        Assert.Equal(CallResponseStatus.Accepted, (await db.Calls.AsNoTracking().SingleAsync()).ResponseStatus);
    }

    [Fact]
    public async Task Bao_den_sau_han_chot_thi_bao_dieu_phoi_mot_lan()
    {
        var (db, d, r, c) = Accepted();
        using var _db = db;
        r.Deadline = DateTimeOffset.Now.AddMinutes(10);
        await db.SaveChangesAsync();
        var n = new RecordingNotifier();
        var prep = Prep(db, n);

        var res = await prep.SetEtaAsync(c.Id, d.Id, 45);
        Assert.True(res.AfterDeadline);
        var msg = Assert.Single(n.DispatcherMessages);
        Assert.Contains("sau hạn chót", msg.Title);
        Assert.Contains("45 phút", msg.Body);

        // Bao lai van tre: khong bao them
        await prep.SetEtaAsync(c.Id, d.Id, 60);
        Assert.Single(n.DispatcherMessages);

        // Kip lai roi tre lai: bao lan nua
        await prep.SetEtaAsync(c.Id, d.Id, 5);
        await prep.SetEtaAsync(c.Id, d.Id, 30);
        Assert.Equal(2, n.DispatcherMessages.Count);
    }

    [Fact]
    public async Task Khong_bao_gio_den_cho_loi_goi_cua_nguoi_khac()
    {
        var (db, _, _, c) = Accepted();
        using var _db = db;
        var stranger = TestDb.AddDonor(db, lngOffset: 0.02);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            Prep(db, new RecordingNotifier()).SetEtaAsync(c.Id, stranger.Id, 15));
    }

    [Fact]
    public async Task Khong_bao_gio_den_khi_loi_goi_da_ket_thuc()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.CancelledByDonor);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Prep(db, new RecordingNotifier()).SetEtaAsync(c.Id, d.Id, 15));
    }

    /// <summary>Doi trang thai loi goi o mot DbContext khac ngay truoc khi luu.</summary>
    private sealed class CancelJustBeforeSave : SaveChangesInterceptor
    {
        private readonly string _db;
        private readonly Guid _callId;
        private bool _fired;
        public CancelJustBeforeSave(string db, Guid callId) { _db = db; _callId = callId; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (!_fired)
            {
                _fired = true;
                using var other = TestDb.Create(_db);
                var c = await other.Calls.FirstAsync(x => x.Id == _callId, ct);
                c.ResponseStatus = CallResponseStatus.CancelledByDonor;
                await other.SaveChangesAsync(ct);
            }
            return result;
        }
    }

    [Fact]
    public async Task Bao_gio_den_dung_luc_vua_huy_o_may_khac_thi_409_khong_ghi_de()
    {
        var name = "bd-eta-race-" + Guid.NewGuid();
        var (seed, d, _, c) = Accepted(name);
        seed.Dispose();

        using var db = TestDb.Create(name, new CancelJustBeforeSave(name, c.Id));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Prep(db, new RecordingNotifier()).SetEtaAsync(c.Id, d.Id, 20));
        Assert.Contains("cap nhat o noi khac", ex.Message);

        using var check = TestDb.Create(name);
        var saved = await check.Calls.SingleAsync();
        Assert.Equal(CallResponseStatus.CancelledByDonor, saved.ResponseStatus);
        Assert.Null(saved.EtaAt);
    }

    // ---------------------------------------------------------------
    // Ho tro tinh gio den
    // ---------------------------------------------------------------

    [Fact]
    public void Gio_den_uu_tien_gio_nguoi_hien_bao()
    {
        var eta = DateTimeOffset.Now.AddMinutes(17);
        var responded = DateTimeOffset.Now.AddMinutes(-5);
        Assert.Equal(eta, ArrivalPrepService.ExpectedArrival(eta, responded, 12));
    }

    [Fact]
    public void Chua_bao_thi_uoc_tinh_tu_luc_nhan_loi_cong_thoi_gian_di()
    {
        var responded = DateTimeOffset.Now.AddMinutes(-5);
        Assert.Equal(responded.AddMinutes(12), ArrivalPrepService.ExpectedArrival(null, responded, 12));
        Assert.Equal(responded, ArrivalPrepService.ExpectedArrival(null, responded, -3));
        Assert.Null(ArrivalPrepService.ExpectedArrival(null, null, 12));
    }
}
