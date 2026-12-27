using System.Security.Claims;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.Offers;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BloodDispatch.Tests.CheckIn;

// =====================================================================
// Tinh nang D - ma QR ky so co han + tiep nhan nguoi tu den.
// =====================================================================

internal static class Qr
{
    public static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    public static QrTokenService Service(TimeSpan? ttl = null) => new(Key, ttl ?? TimeSpan.FromMinutes(10));

    public static string For(Guid donorId, DateTimeOffset? at = null) =>
        Service().Issue(donorId, at ?? DateTimeOffset.Now).Token;
}

public class QrTokenServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 15, 30, TimeSpan.FromHours(7));

    [Fact]
    public void Ky_roi_doc_lai_dung_nguoi_va_gio_het_han()
    {
        var svc = Qr.Service();
        var id = Guid.NewGuid();
        var (token, expires) = svc.Issue(id, Now);

        Assert.StartsWith("BD1.", token);
        Assert.Equal(58, token.Length);   // "BD1." + 40 byte base64url
        Assert.DoesNotContain('+', token);
        Assert.DoesNotContain('/', token);
        Assert.DoesNotContain('=', token);
        Assert.Equal(Now.AddMinutes(10), expires);
        Assert.Equal(Now.Offset, expires.Offset);

        var v = svc.Verify(token, Now.AddMinutes(9));
        Assert.True(v.Ok);
        Assert.Equal(id, v.DonorId);
        Assert.Equal(expires, v.ExpiresAt);
        Assert.True(svc.Verify("  " + token + " ", Now).Ok);
    }

    [Fact]
    public void Het_han_sau_ttl_cho_lech_dong_ho_30_giay()
    {
        var svc = Qr.Service();
        var (token, expires) = svc.Issue(Guid.NewGuid(), Now);

        Assert.True(svc.Verify(token, expires.AddSeconds(29)).Ok);
        var late = svc.Verify(token, expires.AddSeconds(31));
        Assert.Equal(QrError.Expired, late.Error);
        Assert.False(late.Ok);
        Assert.Contains("hết hạn", late.Message);
    }

    [Fact]
    public void Sua_mot_ky_tu_hoac_doi_khoa_thi_sai_chu_ky()
    {
        var svc = Qr.Service();
        var (token, _) = svc.Issue(Guid.NewGuid(), Now);

        // Doi mot ky tu o giua phan ma nguoi hien (van la base64url hop le)
        int i = 10;
        char swapped = token[i] == 'A' ? 'B' : 'A';
        var tampered = token[..i] + swapped + token[(i + 1)..];
        Assert.Equal(QrError.BadSignature, svc.Verify(tampered, Now).Error);

        var other = new QrTokenService(Enumerable.Repeat((byte)7, 32).ToArray(), TimeSpan.FromMinutes(10));
        Assert.Equal(QrError.BadSignature, other.Verify(token, Now).Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.com")]
    [InlineData("BD1.")]
    [InlineData("BD1.abc")]
    [InlineData("BD1.a")]
    [InlineData("BD1.!!!!")]
    [InlineData("bd1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Ma_khong_dung_dang_thi_khong_doc_duoc(string? raw)
        => Assert.Equal(QrError.Malformed, Qr.Service().Verify(raw, Now).Error);

    [Fact]
    public void Ma_cu_khong_chu_ky_bi_tu_choi_ro_ly_do()
    {
        var v = Qr.Service().Verify($"BLOODDISPATCH:DONOR:{Guid.NewGuid()}", Now);
        Assert.Equal(QrError.Legacy, v.Error);
        Assert.Contains("cập nhật ứng dụng", v.Message);
    }

    [Fact]
    public void Khoa_ngan_bi_chan()
        => Assert.Throws<ArgumentException>(() => new QrTokenService(new byte[31], TimeSpan.FromMinutes(1)));

    private static IConfiguration Cfg(params (string Key, string? Value)[] pairs) =>
        new ConfigurationBuilder().AddInMemoryCollection(pairs.Select(p => new KeyValuePair<string, string?>(p.Key, p.Value))).Build();

    [Fact]
    public void Khoa_suy_tu_jwt_on_dinh_va_khac_khoa_jwt()
    {
        var jwt = new string('k', 40);
        var a = new QrTokenService(Cfg(("Jwt:Key", jwt)));
        var b = new QrTokenService(Cfg(("Jwt:Key", jwt)));
        var c = new QrTokenService(Cfg(("Jwt:Key", new string('z', 40))));

        var (token, _) = a.Issue(Guid.NewGuid(), Now);
        Assert.True(b.Verify(token, Now).Ok);
        Assert.Equal(QrError.BadSignature, c.Verify(token, Now).Error);
        Assert.NotEqual(System.Text.Encoding.UTF8.GetBytes(jwt), QrTokenService.DeriveKey(jwt));
        Assert.Equal(32, QrTokenService.DeriveKey(jwt).Length);
        Assert.Equal(TimeSpan.FromMinutes(10), a.Ttl);
    }

    [Fact]
    public void Cau_hinh_ky_bang_khoa_suy_ra_khong_dung_thang_khoa_jwt()
    {
        var jwt = new string('k', 40);
        var fromConfig = new QrTokenService(Cfg(("Jwt:Key", jwt)));
        var derived = new QrTokenService(QrTokenService.DeriveKey(jwt), TimeSpan.FromMinutes(10));
        var rawJwt = new QrTokenService(System.Text.Encoding.UTF8.GetBytes(jwt), TimeSpan.FromMinutes(10));
        var id = Guid.NewGuid();

        Assert.True(fromConfig.Verify(derived.Issue(id, Now).Token, Now).Ok);
        Assert.Equal(QrError.BadSignature, fromConfig.Verify(rawJwt.Issue(id, Now).Token, Now).Error);
    }

    [Fact]
    public void Do_dai_sai_la_ma_khong_doc_duoc_khong_phai_sai_chu_ky()
    {
        var svc = Qr.Service();
        var (token, _) = svc.Issue(Guid.NewGuid(), Now);
        static string Enc(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        static byte[] Dec(string s)
        {
            var b = s.Replace('-', '+').Replace('_', '/');
            return Convert.FromBase64String(b.PadRight(b.Length + (4 - b.Length % 4) % 4, '='));
        }

        var bytes = Dec(token[4..]);
        Assert.Equal(40, bytes.Length);
        Assert.Equal(QrError.Malformed, svc.Verify("BD1." + Enc(bytes.Append((byte)1).ToArray()), Now).Error);
        Assert.Equal(QrError.Malformed, svc.Verify("BD1." + Enc(bytes[..30]), Now).Error);
    }

    [Fact]
    public void Khoa_rieng_va_thoi_han_tu_cau_hinh()
    {
        var own = new QrTokenService(Cfg(("Jwt:Key", new string('k', 40)), ("Qr:SigningKey", new string('q', 32)),
            ("Qr:TtlMinutes", "500")));
        var jwtOnly = new QrTokenService(Cfg(("Jwt:Key", new string('k', 40))));
        var (token, expires) = own.Issue(Guid.NewGuid(), Now);

        Assert.Equal(QrError.BadSignature, jwtOnly.Verify(token, Now).Error);
        Assert.Equal(TimeSpan.FromMinutes(60), own.Ttl);   // chan tren 60 phut
        Assert.Equal(Now.AddMinutes(60), expires);

        Assert.Throws<InvalidOperationException>(() =>
            new QrTokenService(Cfg(("Jwt:Key", new string('k', 40)), ("Qr:SigningKey", "ngan"))));
        Assert.Throws<InvalidOperationException>(() => new QrTokenService(Cfg()));
        Assert.Equal(TimeSpan.FromMinutes(1),
            new QrTokenService(Cfg(("Jwt:Key", new string('k', 40)), ("Qr:TtlMinutes", "0"))).Ttl);
    }
}

public class CheckInServiceTests
{
    private static CheckInService Svc(AppDbContext db) => new(db, Qr.Service());

    [Fact]
    public async Task Dang_toi_theo_loi_goi_cua_benh_vien_minh_thi_la_Arrival()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var r = TestDb.AddRequest(db, h);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var res = await Svc(db).ScanAsync(Qr.For(d.Id), h.Id);

        Assert.Equal("Arrival", res.Kind);
        Assert.Equal(c.Id, res.Arrival!.CallId);
        Assert.Equal("Nguyen An", res.Arrival.DonorName);
        Assert.Null(res.OfferId);
    }

    [Fact]
    public async Task Co_lich_hen_da_nhan_o_day_thi_la_Offer_cho_xac_nhan_thi_khong()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = OfferSeed.Donor(db, "A");
        var b = OfferSeed.Donor(db, "B");
        var accepted = OfferSeed.Offer(db, a, h, OfferStatus.Accepted);
        OfferSeed.Offer(db, b, h, OfferStatus.Pending);
        await db.SaveChangesAsync();
        var svc = Svc(db);

        var ra = await svc.ScanAsync(Qr.For(a.Id), h.Id);
        Assert.Equal("Offer", ra.Kind);
        Assert.Equal(accepted.Id, ra.OfferId);
        Assert.Equal(accepted.ScheduledAt, ra.OfferScheduledAt);

        Assert.Equal("WalkIn", (await svc.ScanAsync(Qr.For(b.Id), h.Id)).Kind);
    }

    [Fact]
    public async Task Nguoi_tu_den_co_ho_so_toi_thieu_va_yeu_cau_tinh_vao_duoc()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "BV khac");
        var d = OfferSeed.Donor(db);
        d.BloodGroupVerifiedAt = DateTimeOffset.Now.AddDays(-100);
        d.LastDonationDate = OfferSeed.Today.AddDays(-120);
        db.Donations.Add(new Donation { Id = Guid.NewGuid(), DonorId = d.Id, HospitalId = h.Id, DonatedAt = DateTimeOffset.Now.AddDays(-120), VolumeMl = 350 });
        var good = TestDb.AddRequest(db, h, unitsNeeded: 2, group: BloodGroup.AB);
        var platelets = TestDb.AddRequest(db, h);
        platelets.Component = BloodComponent.Platelets;
        TestDb.AddRequest(db, other);
        TestDb.AddRequest(db, h, rh: RhFactor.Negative);
        await db.SaveChangesAsync();

        var (token, expires) = Qr.Service().Issue(d.Id, DateTimeOffset.Now);
        var res = await Svc(db).ScanAsync(token, h.Id);

        Assert.Equal("WalkIn", res.Kind);
        Assert.Equal(expires, res.QrExpiresAt);
        var p = res.Donor;
        Assert.Equal(d.Id, p.DonorId);
        Assert.Equal("Nguyen An", p.Name);
        Assert.Equal(30, p.Age);
        Assert.Equal(60, p.WeightKg);
        Assert.Equal("Male", p.Gender);
        Assert.Equal("O+", p.BloodGroupText);
        Assert.True(p.BloodGroupVerified);
        Assert.Equal(1, p.DonationCount);
        Assert.Equal(d.LastDonationDate!.Value.AddDays(84), p.NextEligibleDate);
        Assert.True(p.EligibleNow);
        Assert.Null(p.IneligibleReason);
        var opt = Assert.Single(p.CompatibleRequests);
        Assert.Equal(good.Id, opt.RequestId);
    }

    [Fact]
    public async Task Ly_do_khong_tiep_nhan_duoc_viet_cho_nhan_vien()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "BV khac");
        var gap = OfferSeed.Donor(db, "A");
        gap.LastDonationDate = OfferSeed.Today.AddDays(-10);
        var called = OfferSeed.Donor(db, "B");
        TestDb.AddCall(db, TestDb.AddRequest(db, other), called, CallResponseStatus.Accepted);
        var booked = OfferSeed.Donor(db, "C");
        OfferSeed.Offer(db, booked, other, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var svc = Svc(db);

        var a = (await svc.ScanAsync(Qr.For(gap.Id), h.Id)).Donor;
        Assert.False(a.EligibleNow);
        Assert.StartsWith("Người hiến có thể hiến lại từ ngày", a.IneligibleReason);

        var b = await svc.ScanAsync(Qr.For(called.Id), h.Id);
        Assert.Equal("WalkIn", b.Kind);    // loi goi o benh vien khac khong phai Arrival o day
        Assert.Contains("bệnh viện khác", b.Donor.IneligibleReason);

        var c = (await svc.ScanAsync(Qr.For(booked.Id), h.Id)).Donor;
        Assert.Contains("đã hẹn hiến tại bệnh viện khác", c.IneligibleReason);
    }

    [Fact]
    public async Task Ma_sai_het_han_hoac_nguoi_khong_ton_tai()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();
        var svc = Svc(db);

        await Assert.ThrowsAsync<ArgumentException>(() => svc.ScanAsync("BD1.xyz", h.Id));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.ScanAsync($"BLOODDISPATCH:DONOR:{d.Id}", h.Id));
        var old = Qr.For(d.Id, DateTimeOffset.Now.AddMinutes(-20));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ScanAsync(old, h.Id));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.ScanAsync(Qr.For(Guid.NewGuid()), h.Id));
    }

    [Fact]
    public async Task Tiep_nhan_nguoi_tu_den_ghi_lan_hien_lan_hai_bi_chan()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();
        var svc = Svc(db);
        var token = Qr.For(d.Id);

        var res = await svc.RecordWalkInAsync(token, h.Id, null);

        Assert.False(res.CountedTowardRequest);
        var don = await db.Donations.AsNoTracking().SingleAsync();
        Assert.Equal(res.DonationId, don.Id);
        Assert.Equal(h.Id, don.HospitalId);
        Assert.Null(don.BloodRequestId);
        Assert.Equal(BloodComponent.WholeBlood, don.Component);
        Assert.Equal(OfferSeed.Today, (await db.Donors.AsNoTracking().SingleAsync()).LastDonationDate);

        var again = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RecordWalkInAsync(token, h.Id, null));
        Assert.Contains("hiến lại từ ngày", again.Message);
        Assert.Single(db.Donations);

        // Ghi duoc nhom mau xet nghiem cho lan hien nay (tinh nang B)
        Assert.True((await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.O, RhFactor.Positive, h.Id, null)).Matched);
    }

    [Fact]
    public async Task Tiep_nhan_tinh_vao_yeu_cau_du_thi_dong()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 1);
        await db.SaveChangesAsync();

        var res = await Svc(db).RecordWalkInAsync(Qr.For(d.Id), h.Id, r.Id);

        Assert.True(res.CountedTowardRequest);
        Assert.Equal("Fulfilled", res.RequestStatus);
        var req = await db.BloodRequests.AsNoTracking().SingleAsync();
        Assert.Equal(1, req.UnitsFulfilled);
        Assert.Equal(RequestStatus.Fulfilled, req.Status);
        Assert.Equal(r.Id, (await db.Donations.AsNoTracking().SingleAsync()).BloodRequestId);
    }

    [Fact]
    public async Task Tiep_nhan_sai_duong_hoac_sai_yeu_cau_thi_khong_ghi_gi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "BV khac");
        var arriving = OfferSeed.Donor(db, "A");
        TestDb.AddCall(db, TestDb.AddRequest(db, h), arriving, CallResponseStatus.Accepted);
        var booked = OfferSeed.Donor(db, "B");
        OfferSeed.Offer(db, booked, h, OfferStatus.Accepted);
        var unfit = OfferSeed.Donor(db, "C");
        unfit.DeferredUntil = DateTimeOffset.Now.AddDays(5);
        var free = OfferSeed.Donor(db, "D");
        var foreign = TestDb.AddRequest(db, other);
        var negative = TestDb.AddRequest(db, h, rh: RhFactor.Negative);
        await db.SaveChangesAsync();
        var svc = Svc(db);

        var e1 = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RecordWalkInAsync(Qr.For(arriving.Id), h.Id, null));
        Assert.Contains("theo lời gọi", e1.Message);
        var e2 = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RecordWalkInAsync(Qr.For(booked.Id), h.Id, null));
        Assert.Contains("theo lịch hẹn", e2.Message);
        var e3 = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RecordWalkInAsync(Qr.For(unfit.Id), h.Id, null));
        Assert.StartsWith("Người hiến đang tạm hoãn", e3.Message);

        await Assert.ThrowsAsync<ArgumentException>(() => svc.RecordWalkInAsync(Qr.For(free.Id), h.Id, foreign.Id));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.RecordWalkInAsync(Qr.For(free.Id), h.Id, negative.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.RecordWalkInAsync(Qr.For(free.Id, DateTimeOffset.Now.AddMinutes(-15)), h.Id, null));

        Assert.Empty(db.Donations);
        Assert.Null((await db.Donors.AsNoTracking().SingleAsync(x => x.Id == free.Id)).LastDonationDate);
    }

    [Fact]
    public async Task Hai_may_bam_tiep_nhan_cung_luc_chi_mot_lan_hien()
    {
        var name = "bd-walkin-race-" + Guid.NewGuid();
        Guid donorId, hospitalId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            var d = OfferSeed.Donor(seed);
            await seed.SaveChangesAsync();
            (donorId, hospitalId) = (d.Id, h.Id);
        }

        var token = Qr.For(donorId);
        // May 1 cham o buoc ghi: may 2 chay chen vao dung luc nay. Khong co
        // khoa theo nguoi hien thi may 2 van thay "chua hien" va ghi them.
        using var db1 = TestDb.Create(name, new SlowSave(TimeSpan.FromMilliseconds(300)));
        using var db2 = TestDb.Create(name);
        var results = await Task.WhenAll(
            Attempt(new CheckInService(db1, Qr.Service()), token, hospitalId),
            Attempt(new CheckInService(db2, Qr.Service()), token, hospitalId));

        Assert.Equal(1, results.Count(ok => ok));
        using var check = TestDb.Create(name);
        Assert.Single(check.Donations);

        static async Task<bool> Attempt(CheckInService svc, string token, Guid hospitalId)
        {
            try
            {
                await svc.RecordWalkInAsync(token, hospitalId, null);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }
}

internal sealed class SlowSave(TimeSpan delay) : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
{
    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
        Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
        CancellationToken ct = default)
    {
        await Task.Delay(delay, ct);
        return result;
    }
}

public class CheckInApiTests
{
    private static ControllerContext As(params Claim[] claims) => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
    };

    private static DispatcherHomeController Api(AppDbContext db, ControllerContext ctx) =>
        new(db, new CheckInService(db, Qr.Service())) { ControllerContext = ctx };

    [Fact]
    public async Task Quet_va_tiep_nhan_theo_quyen()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();
        var token = Qr.For(d.Id);

        var dispatcher = Api(db, As(new Claim(ClaimTypes.Role, "Dispatcher"), new Claim("hospitalId", h.Id.ToString())));
        var scan = Assert.IsType<ScanResultDto>(Assert.IsType<OkObjectResult>(
            (await dispatcher.Scan(new ScanDto { Qr = token }, null, default)).Result).Value);
        Assert.Equal("WalkIn", scan.Kind);

        // Quan tri vien phai chon benh vien
        var admin = Api(db, As(new Claim(ClaimTypes.Role, "Admin")));
        Assert.IsType<BadRequestObjectResult>((await admin.Scan(new ScanDto { Qr = token }, null, default)).Result);
        Assert.IsType<OkObjectResult>((await admin.Scan(new ScanDto { Qr = token }, h.Id, default)).Result);

        // Dieu phoi vien chua gan benh vien
        var noHospital = Api(db, As(new Claim(ClaimTypes.Role, "Dispatcher")));
        Assert.Equal(403, Assert.IsType<ObjectResult>((await noHospital.Scan(new ScanDto { Qr = token }, null, default)).Result).StatusCode);

        Assert.IsType<BadRequestObjectResult>((await dispatcher.Scan(new ScanDto { Qr = "rac" }, null, default)).Result);
        Assert.IsType<ConflictObjectResult>((await dispatcher.Scan(
            new ScanDto { Qr = Qr.For(d.Id, DateTimeOffset.Now.AddMinutes(-15)) }, null, default)).Result);
        Assert.IsType<NotFoundObjectResult>((await dispatcher.Scan(new ScanDto { Qr = Qr.For(Guid.NewGuid()) }, null, default)).Result);

        var walk = Assert.IsType<WalkInResultDto>(Assert.IsType<OkObjectResult>(
            (await dispatcher.WalkIn(new WalkInDto { Qr = token }, null, default)).Result).Value);
        Assert.Equal(walk.DonationId, (await db.Donations.SingleAsync()).Id);
        Assert.IsType<ConflictObjectResult>((await dispatcher.WalkIn(new WalkInDto { Qr = token }, null, default)).Result);
    }

    [Fact]
    public async Task Trang_chu_nguoi_hien_tra_ma_ky_so_va_lay_ma_moi_duoc()
    {
        using var db = TestDb.Create();
        TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();
        var svc = Qr.Service();
        var api = new DonorHomeController(db, svc)
        {
            ControllerContext = As(new Claim(ClaimTypes.NameIdentifier, d.UserId.ToString()))
        };

        var home = Assert.IsType<DonorHomeDto>(Assert.IsType<OkObjectResult>((await api.Get(default)).Result).Value);
        Assert.StartsWith("BD1.", home.QrPayload);
        Assert.DoesNotContain(d.Id.ToString(), home.QrPayload);
        var v = svc.Verify(home.QrPayload, DateTimeOffset.Now);
        Assert.True(v.Ok);
        Assert.Equal(d.Id, v.DonorId);
        Assert.InRange(home.QrExpiresAt, DateTimeOffset.Now.AddMinutes(9), DateTimeOffset.Now.AddMinutes(11));

        var fresh = Assert.IsType<DonorQrDto>(Assert.IsType<OkObjectResult>((await api.GetQr(default)).Result).Value);
        Assert.Equal(d.Id, svc.Verify(fresh.Payload, DateTimeOffset.Now).DonorId);
        // Ung dung dem theo so giay con lai, khong theo dong ho dien thoai.
        Assert.InRange(fresh.ExpiresInSeconds, 590, 600);
        Assert.InRange(home.QrExpiresInSeconds, 590, 600);

        var stranger = new DonorHomeController(db, svc)
        {
            ControllerContext = As(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()))
        };
        Assert.IsType<NotFoundObjectResult>((await stranger.GetQr(default)).Result);
        var anonymous = new DonorHomeController(db, svc) { ControllerContext = As() };
        Assert.IsType<UnauthorizedResult>((await anonymous.GetQr(default)).Result);
    }
}
