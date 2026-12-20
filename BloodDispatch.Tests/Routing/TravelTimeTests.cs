using System.Globalization;
using System.Net;
using System.Text;
using BloodDispatch.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BloodDispatch.Tests.Routing;

// =====================================================================
// Muc 6.6 - thoi gian di chuyen theo duong that (OSRM Table API).
//
// May chu OSRM gia: doc toa do trong URL, tra thoi gian theo bang cho
// truoc. Du lieu "that" (Fixture) chep tu osrm-routed 6.0 chay ho so
// tools/osrm/xe_may.lua tren mot ban do nho.
// =====================================================================

internal sealed class FakeOsrm : HttpMessageHandler
{
    private readonly object _gate = new();
    public List<string> Paths { get; } = new();

    /// <summary>Thoi gian (giay) theo "kinh do,vi do"; null = khong co duong.</summary>
    public Dictionary<string, double?> Seconds { get; } = new();

    /// <summary>Doi cach tra loi cho lan goi thu n (0-based). Tra null = dung bang Seconds.</summary>
    public Func<int, HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>?>? Override { get; set; }

    public int Count { get { lock (_gate) return Paths.Count; } }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        int n;
        lock (_gate)
        {
            n = Paths.Count;
            Paths.Add(request.RequestUri!.PathAndQuery);
        }
        if (Override?.Invoke(n, request, ct) is { } custom) return await custom;

        // /table/v1/driving/lng,lat;lng,lat?...
        string coords = request.RequestUri!.AbsolutePath.Split('/').Last();
        var points = coords.Split(';');
        var row = new List<string> { "0" };
        foreach (var p in points.Skip(1))
            row.Add(Seconds.TryGetValue(p, out var s) && s is { } v
                ? v.ToString(CultureInfo.InvariantCulture)
                : "null");
        return Json($"{{\"code\":\"Ok\",\"durations\":[[{string.Join(',', row)}]]}}");
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK)
        => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

internal sealed class FakeHttpFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name)
        => new(handler, disposeHandler: false) { BaseAddress = new Uri("http://osrm.test/") };
}

internal sealed class ManualClock : TimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => UtcNow;
}

public class TravelTimeTests
{
    private static readonly GeoPoint Hospital = new(10.757, 106.66);

    // Diem den va thoi gian THAT do osrm-routed + xe_may.lua tra ve:
    // {"code":"Ok","durations":[[0,196.8,1383.3,null]]}
    private static readonly TravelLeg Near = new(Guid.NewGuid(), new(10.757, 106.68), 2187);   // duong chinh
    private static readonly TravelLeg Far = new(Guid.NewGuid(), new(10.757, 106.72), 6562);    // phai vong, khong vao cao toc
    private static readonly TravelLeg Cut = new(Guid.NewGuid(), new(10.748, 106.67), 2000);    // khong co duong cho xe may

    private const string Fixture = "{\"code\":\"Ok\",\"durations\":[[0,196.8,1383.3,null]],"
        + "\"sources\":[{\"location\":[106.66,10.757]}],\"destinations\":[{\"location\":[106.66,10.757]},"
        + "{\"location\":[106.68,10.757]},{\"location\":[106.72,10.757]},{\"location\":[106.67,10.748]}]}";

    // Thu Hai 21/12/2026, gio Viet Nam
    private static DateTimeOffset Mon(int h, int m = 0) => new(2026, 12, 21, h, m, 0, TimeSpan.FromHours(7));
    private static readonly DateTimeOffset OffPeak = Mon(11);

    private static List<RushHourWindow> DefaultRush() => new()
    {
        new() { Start = "06:30", End = "08:30", Factor = 1.4 },
        new() { Start = "16:30", End = "19:00", Factor = 1.5 }
    };

    private static RoutingOptions On(Action<RoutingOptions>? tweak = null)
    {
        var o = new RoutingOptions { Enabled = true, RushHours = DefaultRush() };
        tweak?.Invoke(o);
        return o;
    }

    private static (OsrmTravelTimeProvider P, FakeOsrm Osrm, ManualClock Clock) Make(RoutingOptions o)
    {
        var osrm = new FakeOsrm();
        osrm.Seconds["106.68,10.757"] = 196.8;
        osrm.Seconds["106.72,10.757"] = 1383.3;
        osrm.Seconds["106.67,10.748"] = null;
        var clock = new ManualClock();
        var p = new OsrmTravelTimeProvider(Options.Create(o), new FakeHttpFactory(osrm),
            NullLogger<OsrmTravelTimeProvider>.Instance, clock);
        return (p, osrm, clock);
    }

    /// <summary>Khoa toa do nhu trong URL: kinh do, vi do, toi da 5 chu so.</summary>
    private static string K(GeoPoint g)
        => $"{Math.Round(g.Lng, 5).ToString("0.#####", CultureInfo.InvariantCulture)},{Math.Round(g.Lat, 5).ToString("0.#####", CultureInfo.InvariantCulture)}";

    private static int Straight(TravelLeg l, double rush = 1.0)
        => (int)Math.Ceiling(Math.Round(l.StraightMeters / 1000.0 / 22.0 * 60 * rush, 6));

    // ------------------------------------------------------------------
    // Gio cao diem
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(6, 29, 1.0)]
    [InlineData(6, 30, 1.4)]   // tinh ca phut bat dau
    [InlineData(8, 29, 1.4)]
    [InlineData(8, 30, 1.0)]   // khong tinh phut ket thuc
    [InlineData(12, 0, 1.0)]
    [InlineData(17, 0, 1.5)]
    [InlineData(18, 59, 1.5)]
    [InlineData(19, 0, 1.0)]
    public void He_so_gio_cao_diem_ngay_thuong(int h, int m, double expected)
        => Assert.Equal(expected, RushHours.FactorAt(DefaultRush(), Mon(h, m)));

    [Fact]
    public void Cuoi_tuan_khong_tinh_tru_khi_cau_hinh_ca_tuan()
    {
        var sat = new DateTimeOffset(2026, 12, 26, 7, 0, 0, TimeSpan.FromHours(7));
        var sun = sat.AddDays(1);
        Assert.Equal(1.0, RushHours.FactorAt(DefaultRush(), sat));
        Assert.Equal(1.0, RushHours.FactorAt(DefaultRush(), sun));

        var all = new List<RushHourWindow> { new() { Start = "06:30", End = "08:30", Factor = 1.3, WeekdaysOnly = false } };
        Assert.Equal(1.3, RushHours.FactorAt(all, sat));
        Assert.Equal(1.3, RushHours.FactorAt(all, sun));
    }

    [Fact]
    public void Tinh_theo_gio_cua_chinh_thoi_diem_truyen_vao()
    {
        var vn = Mon(7);                                   // 07:00 Viet Nam
        Assert.Equal(1.4, RushHours.FactorAt(DefaultRush(), vn));
        Assert.Equal(1.0, RushHours.FactorAt(DefaultRush(), vn.ToUniversalTime()));  // 00:00 UTC
    }

    [Fact]
    public void Khung_viet_sai_bi_bo_qua_he_so_bi_chan_trong_khoang()
    {
        var w = new List<RushHourWindow>
        {
            new() { Start = "7h", End = "9h", Factor = 2.0 },          // sai dinh dang
            new() { Start = "09:00", End = "08:00", Factor = 2.0 },    // ket thuc truoc bat dau
            new() { Start = "06:00", End = "10:00", Factor = double.NaN },
            new() { Start = "06:00", End = "10:00", Factor = 0.5 },    // < 1 -> 1
        };
        Assert.Equal(1.0, RushHours.FactorAt(w, Mon(7, 30)));
        Assert.Equal(1.0, RushHours.FactorAt(null, Mon(7, 30)));

        // Khung qua nua dem / nguoc chieu khong hop le
        Assert.False(RushHours.TryParse(new RushHourWindow { Start = "22:00", End = "02:00", Factor = 1.2 }, out _, out _));
        Assert.False(RushHours.TryParse(new RushHourWindow { Start = "08:00", End = "08:00", Factor = 1.2 }, out _, out _));
        Assert.True(RushHours.TryParse(new RushHourWindow { Start = "06:30", End = "08:30", Factor = 1.2 }, out var s0, out var e0));
        Assert.Equal(new TimeOnly(6, 30), s0);
        Assert.Equal(new TimeOnly(8, 30), e0);

        var typo = new List<RushHourWindow> { new() { Start = "06:00", End = "10:00", Factor = 15 } };
        Assert.Equal(RushHours.MaxFactor, RushHours.FactorAt(typo, Mon(7, 30)));

        var overlap = new List<RushHourWindow>
        {
            new() { Start = "06:00", End = "10:00", Factor = 1.2 },
            new() { Start = "07:00", End = "08:00", Factor = 1.6 },
        };
        Assert.Equal(1.6, RushHours.FactorAt(overlap, Mon(7, 30)));
        Assert.Equal(1.2, RushHours.FactorAt(overlap, Mon(9, 0)));
    }

    // ------------------------------------------------------------------
    // Tat / bat
    // ------------------------------------------------------------------

    [Fact]
    public async Task Tat_thi_giu_cong_thuc_cu_va_khong_goi_mang()
    {
        var (p, osrm, _) = Make(new RoutingOptions { Enabled = false, RushHours = DefaultRush() });

        var r = await p.EstimateAsync(Hospital, new[] { Near, Far, Cut }, Mon(17));   // ca gio cao diem

        Assert.Equal(0, osrm.Count);
        Assert.False(r.RoutingEnabled);
        Assert.Equal(1.0, r.RushFactor);
        Assert.Empty(r.RoadIds);
        foreach (var l in new[] { Near, Far, Cut })
            Assert.Equal(StraightLineTravel.Minutes(l.StraightMeters), r.Minutes[l.Id]);
        // Gia tri cu cua DispatchService: ceil(km / 22 * 60)
        Assert.Equal(6, StraightLineTravel.Minutes(2187));
    }

    [Fact]
    public async Task Bat_thi_dung_thoi_gian_OSRM_ai_khong_co_duong_thi_lui_ve_chim_bay()
    {
        var osrm = new FakeOsrm { Override = (_, _, _) => Task.FromResult(FakeOsrm.Json(Fixture)) };
        var p = new OsrmTravelTimeProvider(Options.Create(On()), new FakeHttpFactory(osrm),
            NullLogger<OsrmTravelTimeProvider>.Instance, new ManualClock());
        // Thu tu trong URL theo khoang cach: Near(2187) < Far(6562); de Cut xa nhat cho khop Fixture.
        var cut = Cut with { StraightMeters = 7000 };

        var r = await p.EstimateAsync(Hospital, new[] { Far, cut, Near }, OffPeak);

        Assert.Equal("/table/v1/driving/106.66,10.757;106.68,10.757;106.72,10.757;106.67,10.748?sources=0&annotations=duration",
            Assert.Single(osrm.Paths));
        Assert.True(r.RoutingEnabled);
        Assert.Equal(4, r.Minutes[Near.Id]);     // 196,8 s -> 3,28 phut -> 4
        Assert.Equal(24, r.Minutes[Far.Id]);     // 1383,3 s -> 23,06 phut -> 24
        Assert.Equal(Straight(cut), r.Minutes[cut.Id]);
        Assert.Equal(new HashSet<Guid> { Near.Id, Far.Id }, r.RoadIds.ToHashSet());

        Assert.Equal(TravelTimeSource.Road, r.SourceFor(new[] { Near.Id, Far.Id }));
        Assert.Equal(TravelTimeSource.Mixed, r.SourceFor(new[] { Near.Id, cut.Id }));
        Assert.Equal(TravelTimeSource.StraightLine, r.SourceFor(new[] { cut.Id }));
        Assert.Equal(TravelTimeSource.StraightLine, r.SourceFor(Array.Empty<Guid>()));
    }

    [Fact]
    public async Task URL_luon_dung_dau_cham_du_may_dat_tieng_Viet()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("vi-VN");
            var (p, osrm, _) = Make(On());
            var r = await p.EstimateAsync(new GeoPoint(10.7570123, 106.6600456), new[] { Near }, OffPeak);

            Assert.Equal("/table/v1/driving/106.66005,10.75701;106.68,10.757?sources=0&annotations=duration",
                Assert.Single(osrm.Paths));
            Assert.Contains(Near.Id, r.RoadIds);
        }
        finally
        {
            CultureInfo.CurrentCulture = old;
            CultureInfo.CurrentUICulture = old;
        }
    }

    [Fact]
    public async Task Gio_cao_diem_va_he_so_giao_thong_nhan_vao_ca_duong_that_lan_uoc_tinh()
    {
        var (p, _, _) = Make(On(o => o.TrafficFactor = 1.2));

        var r = await p.EstimateAsync(Hospital, new[] { Near, Cut }, Mon(17));

        Assert.Equal(1.5, r.RushFactor);
        Assert.Equal(6, r.Minutes[Near.Id]);                 // 3,28 * 1,2 * 1,5 = 5,9 -> 6
        Assert.Equal(Straight(Cut, 1.5), r.Minutes[Cut.Id]); // chim bay chi nhan gio cao diem
        Assert.True(r.Minutes[Cut.Id] > StraightLineTravel.Minutes(Cut.StraightMeters));
    }

    [Fact]
    public async Task Lam_tron_khong_bi_sai_so_dau_phay_dong()
    {
        // 400 s = 6,67 phut; * 1,3 * 1,5 = 13,000000000000002 trong so thuc -> phai la 13
        var (p, osrm, _) = Make(On(o => o.TrafficFactor = 1.3));
        osrm.Seconds["106.68,10.757"] = 400;

        var r = await p.EstimateAsync(Hospital, new[] { Near }, Mon(17));

        Assert.Equal(13, r.Minutes[Near.Id]);
    }

    // ------------------------------------------------------------------
    // Ai duoc hoi OSRM
    // ------------------------------------------------------------------

    [Fact]
    public async Task Nguoi_chac_chan_bi_loai_khong_duoc_hoi_OSRM()
    {
        var (p, osrm, _) = Make(On());
        var skip = Far with { Route = false };

        var r = await p.EstimateAsync(Hospital, new[] { Near, skip }, OffPeak);

        Assert.DoesNotContain("106.72", Assert.Single(osrm.Paths));
        Assert.Equal(Straight(skip), r.Minutes[skip.Id]);
        Assert.DoesNotContain(skip.Id, r.RoadIds);
    }

    [Fact]
    public async Task Chi_hoi_toi_da_N_nguoi_gan_nhat()
    {
        var (p, osrm, _) = Make(On(o => o.MaxRoutedCandidates = 2));
        var legs = Enumerable.Range(1, 4)
            .Select(i => new TravelLeg(Guid.NewGuid(), new(10.757, 106.66 + i * 0.01), i * 1000.0))
            .ToList();
        foreach (var l in legs) osrm.Seconds[K(l.To)] = 60;

        var r = await p.EstimateAsync(Hospital, legs.AsEnumerable().Reverse().ToList(), OffPeak);

        var path = Assert.Single(osrm.Paths);
        Assert.Contains("106.67,10.757;106.68,10.757?", path);   // hai nguoi gan nhat
        Assert.Equal(new HashSet<Guid> { legs[0].Id, legs[1].Id }, r.RoadIds.ToHashSet());
        Assert.Equal(Straight(legs[3]), r.Minutes[legs[3].Id]);
    }

    [Fact]
    public async Task Chia_lo_khi_nhieu_diem_den_va_ghep_dung_nguoi()
    {
        var (p, osrm, _) = Make(On(o => o.MaxDestinationsPerCall = 2));
        var legs = Enumerable.Range(1, 5)
            .Select(i => new TravelLeg(Guid.NewGuid(), new(10.757, 106.66 + i * 0.01), i * 1000.0))
            .ToList();
        for (int i = 0; i < legs.Count; i++)
            osrm.Seconds[K(legs[i].To)] = (i + 1) * 60 * 10;

        var r = await p.EstimateAsync(Hospital, legs, OffPeak);

        Assert.Equal(3, osrm.Count);
        Assert.All(osrm.Paths, path => Assert.True(path.Split('?')[0].Split(';').Length <= 3));
        for (int i = 0; i < legs.Count; i++)
            Assert.Equal((i + 1) * 10, r.Minutes[legs[i].Id]);
    }

    [Fact]
    public async Task Khong_co_ai_thi_khong_goi()
    {
        var (p, osrm, _) = Make(On());
        var r = await p.EstimateAsync(Hospital, Array.Empty<TravelLeg>(), OffPeak);
        Assert.Equal(0, osrm.Count);
        Assert.Empty(r.Minutes);
    }

    // ------------------------------------------------------------------
    // Loi -> lui ve duong chim bay, khong bao gio lam hong dieu phoi
    // ------------------------------------------------------------------

    public static IEnumerable<object[]> BadAnswers() => new[]
    {
        new object[] { "500", (Func<HttpResponseMessage>)(() => FakeOsrm.Json("{}", HttpStatusCode.InternalServerError)) },
        new object[] { "429", (Func<HttpResponseMessage>)(() => FakeOsrm.Json("{\"code\":\"TooBig\"}", HttpStatusCode.TooManyRequests)) },
        new object[] { "code", (Func<HttpResponseMessage>)(() => FakeOsrm.Json("{\"code\":\"NoTable\",\"durations\":[[0,1]]}")) },
        new object[] { "cot", (Func<HttpResponseMessage>)(() => FakeOsrm.Json("{\"code\":\"Ok\",\"durations\":[[0]]}")) },
        new object[] { "hang", (Func<HttpResponseMessage>)(() => FakeOsrm.Json("{\"code\":\"Ok\",\"durations\":[[0,1],[0,1]]}")) },
        new object[] { "kieu", (Func<HttpResponseMessage>)(() => FakeOsrm.Json("{\"code\":\"Ok\",\"durations\":{}}")) },
        new object[] { "json", (Func<HttpResponseMessage>)(() => FakeOsrm.Json("<html>bad gateway</html>")) },
    };

    [Theory]
    [MemberData(nameof(BadAnswers))]
    public async Task OSRM_tra_loi_sai_thi_lui_ve_duong_chim_bay(string kind, Func<HttpResponseMessage> answer)
    {
        var (p, osrm, _) = Make(On());
        osrm.Override = (_, _, _) => Task.FromResult(answer());

        var r = await p.EstimateAsync(Hospital, new[] { Near }, OffPeak);

        Assert.Equal(1, osrm.Count);
        Assert.True(r.RoadIds.Count == 0, kind);
        Assert.Equal(Straight(Near), r.Minutes[Near.Id]);
    }

    [Fact]
    public async Task Mat_mang_thi_lui_ve_duong_chim_bay()
    {
        var (p, osrm, _) = Make(On());
        osrm.Override = (_, _, _) => throw new HttpRequestException("Connection refused");

        var r = await p.EstimateAsync(Hospital, new[] { Near }, Mon(7));

        Assert.Empty(r.RoadIds);
        Assert.Equal(Straight(Near, 1.4), r.Minutes[Near.Id]);
    }

    [Fact]
    public async Task Qua_thoi_gian_cho_thi_bo_khong_doi_mai()
    {
        var (p, osrm, _) = Make(On(o => o.TimeoutSeconds = 1));
        osrm.Override = async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(20), ct);
            return FakeOsrm.Json(Fixture);
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = await p.EstimateAsync(Hospital, new[] { Near }, OffPeak);

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
        Assert.Empty(r.RoadIds);
        Assert.Equal(Straight(Near), r.Minutes[Near.Id]);
    }

    [Fact]
    public async Task Nguoi_goi_huy_thi_huy_that_khong_nuot_loi()
    {
        var (p, osrm, _) = Make(On(o => o.TimeoutSeconds = 30));
        osrm.Override = async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(20), ct);
            return FakeOsrm.Json(Fixture);
        };
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => p.EstimateAsync(Hospital, new[] { Near }, OffPeak, cts.Token));
    }

    [Fact]
    public async Task Gia_tri_am_hoac_khong_phai_so_coi_nhu_khong_co_duong()
    {
        var (p, osrm, _) = Make(On());
        osrm.Override = (_, _, _) => Task.FromResult(FakeOsrm.Json("{\"code\":\"Ok\",\"durations\":[[0,-5,\"x\",12]]}"));
        var a = Near;
        var b = Far with { StraightMeters = 3000 };
        var c = Far with { Id = Guid.NewGuid(), StraightMeters = 4000 };

        var r = await p.EstimateAsync(Hospital, new[] { a, b, c }, OffPeak);

        Assert.Equal(new HashSet<Guid> { c.Id }, r.RoadIds.ToHashSet());
        Assert.Equal(1, r.Minutes[c.Id]);
        Assert.Equal(Straight(a), r.Minutes[a.Id]);
    }

    [Fact]
    public async Task Mot_lo_loi_thi_lo_khac_van_dung_roi_tam_nghi_OSRM()
    {
        var (p, osrm, clock) = Make(On(o => { o.MaxDestinationsPerCall = 1; o.FailureCooldownSeconds = 120; }));
        osrm.Override = (_, req, _) => req.RequestUri!.AbsolutePath.Contains("106.72")
            ? Task.FromResult(FakeOsrm.Json("{}", HttpStatusCode.BadGateway))
            : null;

        var r = await p.EstimateAsync(Hospital, new[] { Near, Far }, OffPeak);
        Assert.Equal(2, osrm.Count);
        Assert.Equal(new HashSet<Guid> { Near.Id }, r.RoadIds.ToHashSet());   // Near tu lo tot
        Assert.Equal(Straight(Far), r.Minutes[Far.Id]);

        // Trong thoi gian tam nghi: Far chua co trong bo nho dem nhung khong hoi OSRM
        clock.UtcNow = clock.UtcNow.AddSeconds(60);
        var r2 = await p.EstimateAsync(Hospital, new[] { Near, Far }, OffPeak);
        Assert.Equal(2, osrm.Count);
        Assert.Contains(Near.Id, r2.RoadIds);     // van lay tu bo nho dem
        Assert.DoesNotContain(Far.Id, r2.RoadIds);

        // Het tam nghi: hoi lai
        clock.UtcNow = clock.UtcNow.AddSeconds(61);
        osrm.Override = null;
        var r3 = await p.EstimateAsync(Hospital, new[] { Near, Far }, OffPeak);
        Assert.Equal(3, osrm.Count);
        Assert.Contains(Far.Id, r3.RoadIds);
    }

    [Fact]
    public async Task Tam_nghi_bang_0_thi_lan_sau_hoi_lai_ngay()
    {
        var (p, osrm, _) = Make(On(o => o.FailureCooldownSeconds = 0));
        osrm.Override = (n, _, _) => n == 0 ? Task.FromResult(FakeOsrm.Json("{}", HttpStatusCode.BadGateway)) : null;

        await p.EstimateAsync(Hospital, new[] { Near }, OffPeak);
        var r = await p.EstimateAsync(Hospital, new[] { Near }, OffPeak);

        Assert.Equal(2, osrm.Count);
        Assert.Contains(Near.Id, r.RoadIds);
    }

    // ------------------------------------------------------------------
    // Bo nho dem
    // ------------------------------------------------------------------

    [Fact]
    public async Task Bo_nho_dem_ke_ca_ket_qua_khong_co_duong_va_het_han_thi_hoi_lai()
    {
        var (p, osrm, clock) = Make(On(o => o.CacheMinutes = 30));

        var r1 = await p.EstimateAsync(Hospital, new[] { Near, Cut }, OffPeak);
        var r2 = await p.EstimateAsync(Hospital, new[] { Near, Cut }, OffPeak);
        Assert.Equal(1, osrm.Count);                       // Cut (null) cung khong hoi lai
        Assert.Equal(r1.Minutes[Near.Id], r2.Minutes[Near.Id]);
        Assert.Contains(Near.Id, r2.RoadIds);
        Assert.DoesNotContain(Cut.Id, r2.RoadIds);

        // Cung toa do (lech duoi 1 m) cua nguoi khac cung dung chung
        var twin = new TravelLeg(Guid.NewGuid(), new(10.757000004, 106.680000004), 2187);
        await p.EstimateAsync(Hospital, new[] { twin }, OffPeak);
        Assert.Equal(1, osrm.Count);

        clock.UtcNow = clock.UtcNow.AddMinutes(31);
        await p.EstimateAsync(Hospital, new[] { Near }, OffPeak);
        Assert.Equal(2, osrm.Count);
    }

    [Fact]
    public async Task Tat_bo_nho_dem_thi_lan_nao_cung_hoi()
    {
        var (p, osrm, _) = Make(On(o => o.CacheMinutes = 0));
        await p.EstimateAsync(Hospital, new[] { Near }, OffPeak);
        await p.EstimateAsync(Hospital, new[] { Near }, OffPeak);
        Assert.Equal(2, osrm.Count);
    }

    [Fact]
    public async Task Cau_hinh_vo_ly_van_chay_duoc()
    {
        var (p, osrm, _) = Make(On(o =>
        {
            o.MaxDestinationsPerCall = 0;      // -> 1
            o.TimeoutSeconds = 0;              // -> 1
            o.TrafficFactor = double.NaN;      // -> 1
            o.Profile = " ";                   // -> driving
            o.RushHours = null!;
        }));

        var r = await p.EstimateAsync(Hospital, new[] { Near, Far }, Mon(7));

        Assert.Equal(2, osrm.Count);
        Assert.All(osrm.Paths, path => Assert.StartsWith("/table/v1/driving/", path));
        Assert.Equal(4, r.Minutes[Near.Id]);
        Assert.Equal(1.0, r.RushFactor);
    }

    [Theory]
    [InlineData("http://localhost:5050", "http://localhost:5050/table/v1/driving/x")]
    [InlineData("http://localhost:5050/", "http://localhost:5050/table/v1/driving/x")]
    [InlineData("http://may-chu/osrm", "http://may-chu/osrm/table/v1/driving/x")]
    [InlineData("https://may-chu/osrm/", "https://may-chu/osrm/table/v1/driving/x")]
    public void Dia_chi_may_chu_co_hay_khong_co_dau_gach_deu_dung(string baseUrl, string expected)
    {
        using var c = new HttpClient();
        OsrmTravelTimeProvider.ConfigureClient(c, new RoutingOptions { BaseUrl = baseUrl });
        Assert.Equal(expected, new Uri(c.BaseAddress!, "table/v1/driving/x").ToString());
    }

    [Fact]
    public async Task Tat_hoi_OSRM_bang_MaxRoutedCandidates_0()
    {
        var (p, osrm, _) = Make(On(o => o.MaxRoutedCandidates = 0));
        var r = await p.EstimateAsync(Hospital, new[] { Near }, Mon(17));
        Assert.Equal(0, osrm.Count);
        Assert.Equal(Straight(Near, 1.5), r.Minutes[Near.Id]);
        Assert.True(r.RoutingEnabled);
    }
}
