using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace BloodDispatch.Api.Services;

// =====================================================================
// THOI GIAN DI CHUYEN (muc 6.6)
//
// Truoc day: duong chim bay / 22 km/h cho moi nguoi. Hai nguoi cung cach
// 3 km nhung mot nguoi phai vong qua song duoc coi nhu nhau.
//
// Bay gio (khi bat Dispatch:Routing:Enabled):
//   1. Buoc loc ban kinh bang geography GIU NGUYEN (SQL Server lam).
//   2. Goi Table API cua OSRM TU HOST: mot lan goi lay thoi gian tu benh
//      vien toi ca tram ung vien (khong goi tung tuyen mot).
//   3. Nhan he so giao thong + he so gio cao diem (cau hinh duoc) - OSRM
//      khong biet ket xe.
//   4. Ai OSRM khong tinh duoc (mat mang, het thoi gian cho, khong co
//      duong) thi lui ve duong chim bay - van nhan he so gio cao diem.
//      Dieu phoi KHONG BAO GIO dung lai vi may chu dinh tuyen hong.
//
// Tat (mac dinh): giu nguyen cong thuc cu, khong goi mang - bo mo phong
// va cac so lieu da bao cao van khop.
// =====================================================================

/// <summary>Toa do theo thu tu quen thuoc: vi do, kinh do.</summary>
public readonly record struct GeoPoint(double Lat, double Lng);

/// <param name="Id">Ma nguoi hien.</param>
/// <param name="To">Vi tri nguoi hien.</param>
/// <param name="StraightMeters">Khoang cach duong chim bay (geography).</param>
/// <param name="Route">
/// false = chac chan khong duoc chon (khac nhom, dang tam hoan...) - khong
/// ton luot goi OSRM, dung duong chim bay.
/// </param>
public sealed record TravelLeg(Guid Id, GeoPoint To, double StraightMeters, bool Route = true);

public enum TravelTimeSource
{
    /// <summary>Tat ca uoc tinh theo duong chim bay.</summary>
    StraightLine,
    /// <summary>Tat ca theo duong that (OSRM).</summary>
    Road,
    /// <summary>Mot phan theo duong that, phan con lai uoc tinh.</summary>
    Mixed
}

/// <param name="Minutes">So phut di chuyen cua tung nguoi (da nhan he so).</param>
/// <param name="RoadIds">Nhung nguoi co thoi gian lay tu OSRM.</param>
/// <param name="RoutingEnabled">Dispatch:Routing:Enabled co bat khong.</param>
/// <param name="RushFactor">He so gio cao diem da ap dung (1 = khong).</param>
public sealed record TravelEstimate(
    IReadOnlyDictionary<Guid, int> Minutes,
    IReadOnlySet<Guid> RoadIds,
    bool RoutingEnabled,
    double RushFactor)
{
    /// <summary>Nguon thoi gian cua mot nhom nguoi (vd. nhung nguoi duoc chon).</summary>
    public TravelTimeSource SourceFor(IEnumerable<Guid> ids)
    {
        int total = 0, road = 0;
        foreach (var id in ids)
        {
            total++;
            if (RoadIds.Contains(id)) road++;
        }
        if (road == 0) return TravelTimeSource.StraightLine;
        return road == total ? TravelTimeSource.Road : TravelTimeSource.Mixed;
    }
}

public interface ITravelTimeProvider
{
    Task<TravelEstimate> EstimateAsync(
        GeoPoint origin, IReadOnlyList<TravelLeg> legs, DateTimeOffset at, CancellationToken ct = default);
}

/// <summary>Cong thuc cu: duong chim bay, toc do trung binh trong do thi.</summary>
public static class StraightLineTravel
{
    /// <summary>Toc do di chuyen trung binh trong do thi, km/h (gia tri cu cua DispatchService).</summary>
    public const double UrbanSpeedKmh = 22.0;

    public static int Minutes(double meters)
        => (int)Math.Ceiling(meters / 1000.0 / UrbanSpeedKmh * 60);
}

/// <summary>Khi khong co may chu dinh tuyen (va trong test): cong thuc cu, khong he so.</summary>
public sealed class StraightLineTravelTimeProvider : ITravelTimeProvider
{
    public static readonly StraightLineTravelTimeProvider Instance = new();

    public Task<TravelEstimate> EstimateAsync(
        GeoPoint origin, IReadOnlyList<TravelLeg> legs, DateTimeOffset at, CancellationToken ct = default)
    {
        var minutes = new Dictionary<Guid, int>(legs.Count);
        foreach (var l in legs) minutes[l.Id] = StraightLineTravel.Minutes(l.StraightMeters);
        return Task.FromResult(new TravelEstimate(minutes, new HashSet<Guid>(), false, 1.0));
    }
}

// ---------------------------------------------------------------------
// Cau hinh - muc "Dispatch:Routing" trong appsettings.json
// ---------------------------------------------------------------------

public sealed class RoutingOptions
{
    public const string Section = "Dispatch:Routing";

    /// <summary>Tat = cong thuc cu (duong chim bay / 22 km/h), khong goi mang.</summary>
    public bool Enabled { get; set; }

    /// <summary>Dia chi osrm-routed tu host, vd. http://localhost:5050/</summary>
    public string BaseUrl { get; set; } = "http://localhost:5050/";

    /// <summary>
    /// Ten profile trong URL. osrm-routed chi phuc vu MOT bo du lieu nen
    /// gia tri nay khong doi profile that - profile chon luc osrm-extract.
    /// </summary>
    public string Profile { get; set; } = "driving";

    public int TimeoutSeconds { get; set; } = 4;

    /// <summary>So diem den toi da trong mot lan goi (osrm-routed --max-table-size phai lon hon).</summary>
    public int MaxDestinationsPerCall { get; set; } = 300;

    /// <summary>So ung vien gan nhat duoc hoi OSRM moi lan dieu phoi; xa hon dung duong chim bay.</summary>
    public int MaxRoutedCandidates { get; set; } = 300;

    public int CacheMinutes { get; set; } = 30;

    /// <summary>OSRM loi thi bo qua no trong bay nhieu giay, khong de moi lan dieu phoi cho het thoi gian.</summary>
    public int FailureCooldownSeconds { get; set; } = 120;

    /// <summary>Nhan them cho moi thoi gian cua OSRM (OSRM khong biet ket xe).</summary>
    public double TrafficFactor { get; set; } = 1.0;

    /// <summary>
    /// Khung gio cao diem. Mac dinh RONG o day - dat trong appsettings.json
    /// (bo doc cau hinh NOI THEM vao danh sach co san chu khong thay the).
    /// </summary>
    public List<RushHourWindow> RushHours { get; set; } = new();
}

public sealed class RushHourWindow
{
    /// <summary>"HH:mm", tinh ca phut nay.</summary>
    public string Start { get; set; } = string.Empty;

    /// <summary>"HH:mm", KHONG tinh phut nay. Khung qua nua dem khong ho tro.</summary>
    public string End { get; set; } = string.Empty;

    public double Factor { get; set; } = 1.0;

    /// <summary>true = chi thu Hai den thu Sau.</summary>
    public bool WeekdaysOnly { get; set; } = true;
}

public static class RushHours
{
    /// <summary>He so lon nhat chap nhan - chan loi go nham "15" thay vi "1.5".</summary>
    public const double MaxFactor = 3.0;

    /// <summary>
    /// He so gio cao diem luc [at] (theo gio cua chinh [at]). Nhieu khung
    /// cung khop thi lay he so lon nhat; khung viet sai thi bo qua.
    /// </summary>
    public static double FactorAt(IEnumerable<RushHourWindow>? windows, DateTimeOffset at)
    {
        if (windows is null) return 1.0;
        var t = TimeOnly.FromTimeSpan(at.TimeOfDay);
        bool weekend = at.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

        double factor = 1.0;
        foreach (var w in windows)
        {
            if (!TryParse(w, out var start, out var end)) continue;
            if (w.WeekdaysOnly && weekend) continue;
            if (t >= start && t < end)
                factor = Math.Max(factor, Math.Clamp(w.Factor, 1.0, MaxFactor));
        }
        return factor;
    }

    public static bool TryParse(RushHourWindow w, out TimeOnly start, out TimeOnly end)
    {
        end = default;
        return TimeOnly.TryParseExact(w.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out start)
            && TimeOnly.TryParseExact(w.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out end)
            && end > start
            && double.IsFinite(w.Factor);
    }
}

// ---------------------------------------------------------------------
// OSRM Table API
// ---------------------------------------------------------------------

public sealed class OsrmTravelTimeProvider : ITravelTimeProvider
{
    public const string HttpClientName = "osrm-table";

    private const int MaxCacheEntries = 20_000;

    private readonly RoutingOptions _o;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<OsrmTravelTimeProvider> _logger;
    private readonly TimeProvider _clock;

    // Thoi gian THO cua OSRM (giay, chua nhan he so), theo cap toa do da
    // lam tron. null = OSRM tra loi "khong co duong" - cung luu de khong hoi lai.
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, double? Seconds)> _cache = new();

    // Moc UTC (ticks) truoc do khong goi OSRM vi vua loi.
    private long _downUntilTicks;

    public OsrmTravelTimeProvider(
        IOptions<RoutingOptions> options,
        IHttpClientFactory http,
        ILogger<OsrmTravelTimeProvider> logger,
        TimeProvider? clock = null)
    {
        _o = Normalize(options.Value);
        _http = http;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>
    /// Cau hinh may khach HTTP (Program.cs goi). BaseUrl luon ket thuc bang
    /// "/" de "table/v1/..." noi DUOI duong dan, ke ca khi OSRM dat sau mot
    /// duong dan con nhu http://may-chu/osrm.
    /// </summary>
    public static void ConfigureClient(HttpClient c, RoutingOptions o)
    {
        if (Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var u))
            c.BaseAddress = new Uri(u.AbsoluteUri.EndsWith('/') ? u.AbsoluteUri : u.AbsoluteUri + "/");
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BloodDispatch/1.0 (do an sinh vien)");
        // Gioi han that do provider dat theo TimeoutSeconds; day chi la chan tren.
        c.Timeout = TimeSpan.FromSeconds(35);
    }

    /// <summary>Dua cac gia tri cau hinh ve khoang hop ly - cau hinh sai khong duoc lam dung dieu phoi.</summary>
    internal static RoutingOptions Normalize(RoutingOptions o) => new()
    {
        Enabled = o.Enabled,
        BaseUrl = o.BaseUrl,
        Profile = string.IsNullOrWhiteSpace(o.Profile) ? "driving" : o.Profile.Trim(),
        TimeoutSeconds = Math.Clamp(o.TimeoutSeconds, 1, 30),
        MaxDestinationsPerCall = Math.Clamp(o.MaxDestinationsPerCall, 1, 1000),
        MaxRoutedCandidates = Math.Clamp(o.MaxRoutedCandidates, 0, 5000),
        CacheMinutes = Math.Clamp(o.CacheMinutes, 0, 24 * 60),
        FailureCooldownSeconds = Math.Clamp(o.FailureCooldownSeconds, 0, 3600),
        TrafficFactor = double.IsFinite(o.TrafficFactor) ? Math.Clamp(o.TrafficFactor, 0.5, RushHours.MaxFactor) : 1.0,
        RushHours = o.RushHours?.ToList() ?? new()
    };

    public async Task<TravelEstimate> EstimateAsync(
        GeoPoint origin, IReadOnlyList<TravelLeg> legs, DateTimeOffset at, CancellationToken ct = default)
    {
        if (!_o.Enabled)
            return await StraightLineTravelTimeProvider.Instance.EstimateAsync(origin, legs, at, ct);

        double rush = RushHours.FactorAt(_o.RushHours, at);
        var now = _clock.GetUtcNow();
        var cacheLife = TimeSpan.FromMinutes(_o.CacheMinutes);

        // 1. Lay tu bo nho dem truoc; con lai xep gan -> xa de hoi OSRM.
        var seconds = new Dictionary<Guid, double>();
        var toRoute = new List<(TravelLeg Leg, string Key)>();
        foreach (var leg in legs.Where(l => l.Route).OrderBy(l => l.StraightMeters))
        {
            string key = CacheKey(origin, leg.To);
            if (_cache.TryGetValue(key, out var hit) && now - hit.At < cacheLife)
            {
                if (hit.Seconds is { } s) seconds[leg.Id] = s;
                continue;
            }
            toRoute.Add((leg, key));
        }

        // 2. Hoi OSRM theo tung lo, cac lo chay song song.
        if (toRoute.Count > 0 && _o.MaxRoutedCandidates > 0)
        {
            if (now.UtcTicks < Interlocked.Read(ref _downUntilTicks))
            {
                _logger.LogInformation("Bo qua OSRM (dang tam nghi sau loi), dung duong chim bay cho {Count} nguoi",
                    toRoute.Count);
            }
            else
            {
                var chunks = toRoute.Take(_o.MaxRoutedCandidates).Chunk(_o.MaxDestinationsPerCall).ToArray();
                var results = await Task.WhenAll(chunks.Select(c => FetchAsync(origin, c, ct)));
                bool anyFailed = false;

                for (int i = 0; i < chunks.Length; i++)
                {
                    if (results[i] is not { } row) { anyFailed = true; continue; }
                    for (int j = 0; j < chunks[i].Length; j++)
                    {
                        var (leg, key) = chunks[i][j];
                        if (_cache.Count >= MaxCacheEntries) Trim(now, cacheLife);
                        if (_o.CacheMinutes > 0) _cache[key] = (now, row[j]);
                        if (row[j] is { } s) seconds[leg.Id] = s;
                    }
                }

                if (anyFailed && _o.FailureCooldownSeconds > 0)
                    Interlocked.Exchange(ref _downUntilTicks,
                        now.AddSeconds(_o.FailureCooldownSeconds).UtcTicks);
            }
        }

        // 3. Doi ra phut, nhan he so. Ai khong co thoi gian duong that thi
        //    lui ve duong chim bay.
        var minutes = new Dictionary<Guid, int>(legs.Count);
        var roadIds = new HashSet<Guid>();
        foreach (var leg in legs)
        {
            if (leg.Route && seconds.TryGetValue(leg.Id, out var s))
            {
                minutes[leg.Id] = CeilMinutes(s / 60.0 * _o.TrafficFactor * rush);
                roadIds.Add(leg.Id);
            }
            else
            {
                minutes[leg.Id] = rush == 1.0
                    ? StraightLineTravel.Minutes(leg.StraightMeters)
                    : CeilMinutes(leg.StraightMeters / 1000.0 / StraightLineTravel.UrbanSpeedKmh * 60 * rush);
            }
        }

        _logger.LogInformation(
            "Thoi gian di chuyen: {Road}/{Routable} nguoi theo duong that, he so gio cao diem {Rush}",
            roadIds.Count, legs.Count(l => l.Route), rush);

        return new TravelEstimate(minutes, roadIds, true, rush);
    }

    /// <summary>
    /// Mot lan goi Table API: nguon la benh vien (chi so 0), dich la cac
    /// ung vien. Tra null neu lo nay loi (mat mang, het gio, sai dang...).
    /// </summary>
    private async Task<double?[]?> FetchAsync(
        GeoPoint origin, (TravelLeg Leg, string Key)[] chunk, CancellationToken ct)
    {
        // OSRM nhan KINH DO truoc, VI DO sau; luon dung dau cham thap phan.
        var sb = new StringBuilder("table/v1/")
            .Append(Uri.EscapeDataString(_o.Profile))
            .Append('/');
        AppendPoint(sb, origin);
        foreach (var (leg, _) in chunk)
        {
            sb.Append(';');
            AppendPoint(sb, leg.To);
        }
        sb.Append("?sources=0&annotations=duration");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(_o.TimeoutSeconds));

        try
        {
            var client = _http.CreateClient(HttpClientName);
            using var res = await client.GetAsync(sb.ToString(), cts.Token);
            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("OSRM Table tra ve {Status}", (int)res.StatusCode);
                return null;
            }

            await using var stream = await res.Content.ReadAsStreamAsync(cts.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);
            var root = doc.RootElement;

            if (!root.TryGetProperty("code", out var code) || code.GetString() != "Ok"
                || !root.TryGetProperty("durations", out var durations)
                || durations.ValueKind != JsonValueKind.Array || durations.GetArrayLength() != 1)
            {
                _logger.LogWarning("OSRM Table tra ve du lieu khong dung dang");
                return null;
            }

            var row = durations[0];
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != chunk.Length + 1)
            {
                _logger.LogWarning("OSRM Table tra ve sai so cot");
                return null;
            }

            var result = new double?[chunk.Length];
            for (int j = 0; j < chunk.Length; j++)
            {
                var cell = row[j + 1];
                // null = OSRM khong tim duoc duong (vd. hai do thi khong noi nhau)
                result[j] = cell.ValueKind == JsonValueKind.Number
                            && cell.GetDouble() is var v && double.IsFinite(v) && v >= 0
                    ? v
                    : null;
            }
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("OSRM Table qua {Seconds} giay khong tra loi", _o.TimeoutSeconds);
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException)
        {
            _logger.LogWarning(e, "Khong goi duoc OSRM Table");
            return null;
        }
    }

    private void Trim(DateTimeOffset now, TimeSpan life)
    {
        foreach (var kv in _cache)
            if (now - kv.Value.At >= life) _cache.TryRemove(kv.Key, out _);
        if (_cache.Count >= MaxCacheEntries) _cache.Clear();
    }

    // Lam tron 5 chu so (khoang 1 m): cung toa do thi dung chung bo nho dem,
    // va URL gui di cung dung so da lam tron.
    private static string R(double v) => Math.Round(v, 5).ToString("0.#####", CultureInfo.InvariantCulture);

    private static void AppendPoint(StringBuilder sb, GeoPoint p)
        => sb.Append(R(p.Lng)).Append(',').Append(R(p.Lat));

    private string CacheKey(GeoPoint from, GeoPoint to)
        => string.Join('|', _o.Profile, R(from.Lat), R(from.Lng), R(to.Lat), R(to.Lng));

    /// <summary>Lam tron len so phut, bo sai so dau phay dong (10,0000001 -> 10).</summary>
    internal static int CeilMinutes(double minutes)
        => (int)Math.Ceiling(Math.Round(minutes, 6));
}
