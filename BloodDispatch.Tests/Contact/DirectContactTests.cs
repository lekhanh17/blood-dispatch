using System.Security.Claims;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace BloodDispatch.Tests.Contact;

// =====================================================================
// Lien he truc tiep nguoi hien (goi / SMS / Zalo).
// =====================================================================

public class DirectContactPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.FromHours(7));
    private static readonly TimeSpan Delay = TimeSpan.FromMinutes(5);

    private static ContactDecision Decide(
        CallResponseStatus status,
        bool open = true,
        int sentMinutesAgo = 10,
        int expiresInMinutes = 35,
        bool consent = true,
        string? phone = "0901234567")
        => DirectContactPolicy.Decide(status, open, Now.AddMinutes(-sentMinutesAgo), Now.AddMinutes(expiresInMinutes),
            consent ? Now.AddDays(-30) : null, phone, Now, Delay);

    [Theory]
    [InlineData(CallResponseStatus.Accepted)]
    [InlineData(CallResponseStatus.Donated)]
    [InlineData(CallResponseStatus.NoShow)]
    public void Da_nhan_loi_thi_lo_so_khong_can_dong_y(CallResponseStatus s)
    {
        Assert.Equal(ContactState.Visible, Decide(s, consent: false).State);
        // Ca da dong van lo: can de goi nguoi dang tren duong quay ve.
        Assert.Equal(ContactState.Visible, Decide(s, open: false, consent: false).State);
        Assert.Equal(ContactState.NoPhone, Decide(s, phone: "  ").State);
        Assert.True(Decide(s).CanContact);
    }

    [Theory]
    [InlineData(CallResponseStatus.Declined)]
    [InlineData(CallResponseStatus.Expired)]
    [InlineData(CallResponseStatus.Snoozed)]
    [InlineData(CallResponseStatus.HealthDeferred)]
    [InlineData(CallResponseStatus.CancelledByDonor)]
    [InlineData(CallResponseStatus.RequestClosed)]
    public void Tu_choi_het_han_huy_thi_khong_lien_he(CallResponseStatus s)
    {
        var d = Decide(s);
        Assert.Equal(ContactState.None, d.State);
        Assert.False(d.CanContact);
    }

    [Fact]
    public void Chua_tra_loi_du_dong_y_du_cho_thi_lien_he_duoc()
    {
        var d = Decide(CallResponseStatus.Pending);
        Assert.Equal(ContactState.Available, d.State);
        Assert.True(d.CanContact);
        Assert.Null(d.AvailableAt);
    }

    [Fact]
    public void Chua_tra_loi_vua_gui_thi_cho_dung_moc()
    {
        var d = Decide(CallResponseStatus.Pending, sentMinutesAgo: 2);
        Assert.Equal(ContactState.Waiting, d.State);
        Assert.False(d.CanContact);
        Assert.Equal(Now.AddMinutes(3), d.AvailableAt);

        // Dung moc 5 phut: duoc lien he
        Assert.Equal(ContactState.Available, Decide(CallResponseStatus.Pending, sentMinutesAgo: 5).State);
    }

    [Fact]
    public void Chua_tra_loi_ma_chua_dong_y_hoac_khong_co_so()
    {
        Assert.Equal(ContactState.NoConsent, Decide(CallResponseStatus.Pending, consent: false).State);
        Assert.Equal(ContactState.NoPhone, Decide(CallResponseStatus.Pending, phone: null).State);
        Assert.Equal(ContactState.NoPhone, Decide(CallResponseStatus.Pending, phone: " ").State);
        // Chua dong y thi khong noi la co so hay khong
        Assert.Equal(ContactState.NoConsent, Decide(CallResponseStatus.Pending, consent: false, phone: null).State);
    }

    [Fact]
    public void Ca_da_dong_hoac_loi_goi_het_han_thi_khong_lam_phien()
    {
        Assert.Equal(ContactState.None, Decide(CallResponseStatus.Pending, open: false).State);
        Assert.Equal(ContactState.None, Decide(CallResponseStatus.Pending, expiresInMinutes: 0).State);
        Assert.Equal(ContactState.None, Decide(CallResponseStatus.Pending, expiresInMinutes: -1).State);
        // Het han truoc moc duoc lien he
        Assert.Equal(ContactState.None,
            Decide(CallResponseStatus.Pending, sentMinutesAgo: 1, expiresInMinutes: 4).State);
        Assert.Equal(ContactState.None,
            Decide(CallResponseStatus.Pending, sentMinutesAgo: 1, expiresInMinutes: 3).State);
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(0, 0)]
    [InlineData(-3, 0)]
    [InlineData(500, 60)]
    public void Thoi_gian_cho_bi_chan_trong_khoang(int configured, int expected)
        => Assert.Equal(TimeSpan.FromMinutes(expected),
            new DirectContactOptions { PendingDelayMinutes = configured }.PendingDelay);
}

public class DirectContactApiTests
{
    private static readonly Guid DispatcherUserId = Guid.NewGuid();

    private static ControllerContext AsDispatcherOf(Hospital h, Guid? userId = null) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, (userId ?? DispatcherUserId).ToString()),
                new Claim(ClaimTypes.Role, "Dispatcher"),
                new Claim("hospitalId", h.Id.ToString())
            }, "test"))
        }
    };

    private static RequestsController Api(AppDbContext db, Hospital h, int delayMinutes = 5) =>
        new(db, Services.Dispatch(db, new RecordingNotifier()),
            Options.Create(new DirectContactOptions { PendingDelayMinutes = delayMinutes }))
        {
            ControllerContext = AsDispatcherOf(h)
        };

    private static ApplicationUser UserFor(AppDbContext db, Donor d, string name, string? phone)
    {
        var u = new ApplicationUser
        {
            Id = d.UserId,
            UserName = $"{d.Id}@test",
            Email = $"{d.Id}@test",
            FullName = name,
            PhoneNumber = phone,
            CreatedAt = DateTimeOffset.Now
        };
        db.Users.Add(u);
        return u;
    }

    /// <summary>Mot benh vien, mot yeu cau, va cac nguoi hien voi trang thai cho truoc.</summary>
    private static (Hospital H, BloodRequest R) Seed(AppDbContext db)
    {
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 3);
        return (h, r);
    }

    private static Call PendingCall(AppDbContext db, BloodRequest r, string name, string? phone,
        bool consent, int sentMinutesAgo = 10)
    {
        var d = TestDb.AddDonor(db);
        d.DirectContactConsentAt = consent ? DateTimeOffset.Now.AddDays(-7) : null;
        UserFor(db, d, name, phone);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Pending);
        c.SentAt = DateTimeOffset.Now.AddMinutes(-sentMinutesAgo);
        return c;
    }

    private static async Task<Dictionary<Guid, CallDto>> DetailCalls(RequestsController api, Guid requestId)
    {
        var res = await api.GetDetail(requestId, default);
        var dto = Assert.IsType<RequestDetailDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
        return dto.Rounds.SelectMany(x => x.Calls).ToDictionary(x => x.Id);
    }

    // ------------------------------------------------------------------
    // Man chi tiet
    // ------------------------------------------------------------------

    [Fact]
    public async Task Man_chi_tiet_khong_gui_so_cua_nguoi_chua_nhan_loi()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var ready = PendingCall(db, r, "Nguyen An", "0901 234 567", consent: true);
        var fresh = PendingCall(db, r, "Tran Binh", "0902222222", consent: true, sentMinutesAgo: 1);
        var noConsent = PendingCall(db, r, "Le Chi", "0903333333", consent: false);
        var noPhone = PendingCall(db, r, "Pham Dung", null, consent: true);
        await db.SaveChangesAsync();

        var calls = await DetailCalls(Api(db, h), r.Id);

        Assert.Equal("Available", calls[ready.Id].ContactState);
        Assert.Null(calls[ready.Id].ContactPhone);
        Assert.Null(calls[ready.Id].ContactName);
        Assert.StartsWith("ND-", calls[ready.Id].DisplayName);

        Assert.Equal("Waiting", calls[fresh.Id].ContactState);
        Assert.Equal(fresh.SentAt.AddMinutes(5), calls[fresh.Id].ContactAvailableAt);
        Assert.Null(calls[fresh.Id].ContactPhone);

        Assert.Equal("NoConsent", calls[noConsent.Id].ContactState);
        Assert.Equal("NoPhone", calls[noPhone.Id].ContactState);
        Assert.All(calls.Values, c => Assert.Null(c.ContactPhone));
    }

    [Fact]
    public async Task Nguoi_da_nhan_loi_van_lo_ten_va_so_nhu_truoc()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var d = TestDb.AddDonor(db);           // KHONG dong y lien he truc tiep
        UserFor(db, d, "Vo Em", "0909999999");
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var calls = await DetailCalls(Api(db, h), r.Id);

        Assert.Equal("Visible", calls[c.Id].ContactState);
        Assert.Equal("0909999999", calls[c.Id].ContactPhone);
        Assert.Equal("Vo Em", calls[c.Id].ContactName);
    }

    [Fact]
    public async Task Nguoi_da_nhan_loi_khong_co_so_van_lo_ten_de_don_tiep()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var d = TestDb.AddDonor(db);
        UserFor(db, d, "Vo Em", null);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        var other = TestDb.AddDonor(db);
        UserFor(db, other, "Chua Nhan", "0908888888");
        var pending = TestDb.AddCall(db, r, other, CallResponseStatus.Pending);
        await db.SaveChangesAsync();

        var calls = await DetailCalls(Api(db, h), r.Id);

        Assert.Equal("NoPhone", calls[c.Id].ContactState);
        Assert.Equal("Vo Em", calls[c.Id].ContactName);
        Assert.Null(calls[c.Id].ContactPhone);
        Assert.Null(calls[pending.Id].ContactName);
    }

    [Fact]
    public async Task Ca_da_dong_thi_nguoi_chua_tra_loi_khong_lien_he_duoc()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var c = PendingCall(db, r, "Nguyen An", "0901234567", consent: true);
        r.Status = RequestStatus.Fulfilled;
        await db.SaveChangesAsync();

        var calls = await DetailCalls(Api(db, h), r.Id);
        Assert.Equal("None", calls[c.Id].ContactState);
    }

    [Fact]
    public async Task Thoi_gian_cho_lay_tu_cau_hinh()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var c = PendingCall(db, r, "Nguyen An", "0901234567", consent: true, sentMinutesAgo: 3);
        await db.SaveChangesAsync();

        Assert.Equal("Waiting", (await DetailCalls(Api(db, h, delayMinutes: 5), r.Id))[c.Id].ContactState);
        Assert.Equal("Available", (await DetailCalls(Api(db, h, delayMinutes: 2), r.Id))[c.Id].ContactState);
    }

    // ------------------------------------------------------------------
    // Bam lien he
    // ------------------------------------------------------------------

    [Fact]
    public async Task Bam_lien_he_tra_so_va_ghi_lai_ai_luc_nao_kenh_nao()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var c = PendingCall(db, r, "Nguyen An", " 0901 234 567 ", consent: true);
        var me = new ApplicationUser
        {
            Id = DispatcherUserId, UserName = "dp@test", Email = "dp@test",
            FullName = "Dieu Phoi A", CreatedAt = DateTimeOffset.Now
        };
        db.Users.Add(me);
        await db.SaveChangesAsync();
        var api = Api(db, h);

        var before = DateTimeOffset.Now;
        var res = await api.LogContact(r.Id, c.Id, new LogContactDto { Channel = ContactChannel.Zalo }, default);

        var ok = Assert.IsType<DirectContactResultDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
        Assert.Equal("0901 234 567", ok.Phone);
        Assert.Equal("Nguyen An", ok.Name);
        Assert.Equal(ContactChannel.Zalo, ok.Channel);

        var saved = await db.Calls.AsNoTracking().SingleAsync(x => x.Id == c.Id);
        Assert.Equal(ContactChannel.Zalo, saved.LastContactChannel);
        Assert.Equal(DispatcherUserId, saved.LastContactByUserId);
        Assert.True(saved.LastContactAt >= before);
        Assert.Equal(CallResponseStatus.Pending, saved.ResponseStatus);

        // Man chi tiet hien lai lan lien he kem ten nguoi lien he
        var calls = await DetailCalls(api, r.Id);
        Assert.Equal("Zalo", calls[c.Id].LastContactChannel);
        Assert.Equal("Dieu Phoi A", calls[c.Id].LastContactByName);
        Assert.Equal(saved.LastContactAt, calls[c.Id].LastContactAt);
        Assert.Null(calls[c.Id].ContactPhone);    // van khong lo so trong man chi tiet
    }

    [Fact]
    public async Task Nguoi_da_nhan_loi_bam_lien_he_cung_duoc_ghi_lai()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var d = TestDb.AddDonor(db);
        UserFor(db, d, "Vo Em", "0909999999");
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var res = await Api(db, h).LogContact(r.Id, c.Id, new LogContactDto { Channel = ContactChannel.Phone }, default);

        Assert.IsType<OkObjectResult>(res.Result);
        Assert.Equal(ContactChannel.Phone,
            (await db.Calls.AsNoTracking().SingleAsync(x => x.Id == c.Id)).LastContactChannel);
    }

    [Theory]
    [InlineData("waiting")]
    [InlineData("noconsent")]
    [InlineData("nophone")]
    [InlineData("declined")]
    [InlineData("expired")]
    public async Task Khong_du_dieu_kien_thi_409_va_khong_ghi_gi(string kind)
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var c = kind switch
        {
            "waiting" => PendingCall(db, r, "A", "0901", consent: true, sentMinutesAgo: 1),
            "noconsent" => PendingCall(db, r, "A", "0901", consent: false),
            "nophone" => PendingCall(db, r, "A", null, consent: true),
            _ => PendingCall(db, r, "A", "0901", consent: true)
        };
        if (kind == "declined") c.ResponseStatus = CallResponseStatus.Declined;
        if (kind == "expired") c.ExpiresAt = DateTimeOffset.Now.AddMinutes(-1);
        await db.SaveChangesAsync();

        var res = await Api(db, h).LogContact(r.Id, c.Id, new LogContactDto { Channel = ContactChannel.Phone }, default);

        Assert.IsType<ConflictObjectResult>(res.Result);
        var saved = await db.Calls.AsNoTracking().SingleAsync(x => x.Id == c.Id);
        Assert.Null(saved.LastContactAt);
        Assert.Null(saved.LastContactChannel);
    }

    [Fact]
    public async Task Yeu_cau_benh_vien_khac_hoac_loi_goi_cua_yeu_cau_khac_thi_404()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var other = TestDb.AddHospital(db, "Benh vien khac");
        var c = PendingCall(db, r, "A", "0901", consent: true);
        var r2 = TestDb.AddRequest(db, h);
        await db.SaveChangesAsync();

        var foreign = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier()))
        {
            ControllerContext = AsDispatcherOf(other)
        };
        Assert.IsType<NotFoundObjectResult>(
            (await foreign.LogContact(r.Id, c.Id, new LogContactDto { Channel = ContactChannel.Phone }, default)).Result);

        // Dung benh vien, nhung loi goi khong thuoc yeu cau r2
        Assert.IsType<NotFoundObjectResult>(
            (await Api(db, h).LogContact(r2.Id, c.Id, new LogContactDto { Channel = ContactChannel.Phone }, default)).Result);

        Assert.Null((await db.Calls.AsNoTracking().SingleAsync(x => x.Id == c.Id)).LastContactAt);
    }

    [Fact]
    public async Task Kenh_khong_hop_le_thi_400()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var c = PendingCall(db, r, "A", "0901", consent: true);
        await db.SaveChangesAsync();

        var res = await Api(db, h).LogContact(r.Id, c.Id, new LogContactDto { Channel = (ContactChannel)99 }, default);
        Assert.IsType<BadRequestObjectResult>(res.Result);
    }

    private sealed class AnswerJustBeforeSave(string db, Guid callId) : SaveChangesInterceptor
    {
        private bool _fired;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (!_fired)
            {
                _fired = true;
                using var other = TestDb.Create(db);
                var c = await other.Calls.FirstAsync(x => x.Id == callId, ct);
                c.ResponseStatus = CallResponseStatus.Declined;
                await other.SaveChangesAsync(ct);
                // Bo nho InMemory khong kiem concurrency token -> gia lap nhu SQL Server
                throw new DbUpdateConcurrencyException("Loi goi vua doi trang thai");
            }
            return result;
        }
    }

    [Fact]
    public async Task Nguoi_hien_vua_tra_loi_dung_luc_bam_thi_409()
    {
        var name = "bd-contact-race-" + Guid.NewGuid();
        Guid requestId, callId, hospitalId;
        using (var seed = TestDb.Create(name))
        {
            var (h, r) = Seed(seed);
            var c = PendingCall(seed, r, "A", "0901", consent: true);
            await seed.SaveChangesAsync();
            (requestId, callId, hospitalId) = (r.Id, c.Id, h.Id);
        }

        using var db = TestDb.Create(name, new AnswerJustBeforeSave(name, callId));
        var h2 = await db.Hospitals.SingleAsync(x => x.Id == hospitalId);
        var res = await Api(db, h2).LogContact(requestId, callId, new LogContactDto { Channel = ContactChannel.Sms }, default);

        Assert.IsType<ConflictObjectResult>(res.Result);
    }

    // ------------------------------------------------------------------
    // Dong y cua nguoi hien
    // ------------------------------------------------------------------

    private static DonorsController DonorApi(AppDbContext db, Donor d) => new(db)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, d.UserId.ToString())
                }, "test"))
            }
        }
    };

    [Fact]
    public async Task Nguoi_hien_bat_tat_dong_y_bat_lai_giu_moc_cu()
    {
        using var db = TestDb.Create();
        var d = TestDb.AddDonor(db);
        await db.SaveChangesAsync();
        var api = DonorApi(db, d);

        var me = Assert.IsType<DonorProfileDto>(Assert.IsType<OkObjectResult>((await api.GetMe(default)).Result).Value);
        Assert.False(me.AllowDirectContact);

        Assert.IsType<OkObjectResult>(await api.SetDirectContact(new DirectContactConsentDto { Allow = true }, default));
        var first = (await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).DirectContactConsentAt;
        Assert.NotNull(first);

        await Task.Delay(20);
        await api.SetDirectContact(new DirectContactConsentDto { Allow = true }, default);
        Assert.Equal(first, (await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).DirectContactConsentAt);

        me = Assert.IsType<DonorProfileDto>(Assert.IsType<OkObjectResult>((await api.GetMe(default)).Result).Value);
        Assert.True(me.AllowDirectContact);
        Assert.Equal(first, me.DirectContactConsentAt);

        await api.SetDirectContact(new DirectContactConsentDto { Allow = false }, default);
        Assert.Null((await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).DirectContactConsentAt);
    }

    [Fact]
    public async Task Rut_lai_dong_y_thi_man_dieu_phoi_an_ngay()
    {
        using var db = TestDb.Create();
        var (h, r) = Seed(db);
        var c = PendingCall(db, r, "A", "0901", consent: true);
        await db.SaveChangesAsync();
        var donor = await db.Donors.SingleAsync(x => x.Id == c.DonorId);

        Assert.Equal("Available", (await DetailCalls(Api(db, h), r.Id))[c.Id].ContactState);
        await DonorApi(db, donor).SetDirectContact(new DirectContactConsentDto { Allow = false }, default);
        Assert.Equal("NoConsent", (await DetailCalls(Api(db, h), r.Id))[c.Id].ContactState);
        Assert.IsType<ConflictObjectResult>(
            (await Api(db, h).LogContact(r.Id, c.Id, new LogContactDto { Channel = ContactChannel.Phone }, default)).Result);
    }
}
