using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// TRUNG GIAN CHI DUONG (OSRM)
//
// Ung dung xin tuyen duong qua backend, backend goi may chu dinh tuyen
// OSRM (Open Source Routing Machine) chay tren du lieu OpenStreetMap, roi
// tra ve danh sach diem cua tuyen duong, quang duong va thoi gian.
//
// CHI DUNG DE HIEN THI tren ban do, qua may chu OSRM cong khai. Bo giai
// KHONG dung endpoint nay: khi bat Dispatch:Routing (muc 6.6) no goi Table
// API cua OSRM TU HOST (OsrmTravelTimeProvider) - mot lan goi cho ca tram
// ung vien. Bo mo phong van tinh bang duong chim bay nhu trong bao cao.
//
// Cung cach lam voi TilesController:
//   1. Thiet bi chi can goi duoc backend.
//   2. Ket qua duoc luu dem trong bo nho: cung hai diem thi khong goi lai
//      OSRM trong 24 gio (may chu OSRM cong khai co gioi han luot goi).
//   3. Toa do bi gioi han trong lanh tho Viet Nam, khong the dung endpoint
//      nay de goi toi dia chi tuy y.
//
// Khi OSRM khong phan hoi: tra 503, ung dung hien hai diem va thong bao
// "Khong lay duoc tuyen duong" thay vi bao loi.
// =====================================================================

[ApiController]
[Route("api/routes")]
[Authorize]
public sealed class RoutesController : ControllerBase
{
    private readonly IHttpClientFactory _http;
    private readonly ILogger<RoutesController> _logger;

    // Luu dem don gian trong bo nho, dung chung cho moi yeu cau
    private static readonly ConcurrentDictionary<string, (DateTimeOffset At, RouteDto Route)> Cache = new();
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);
    private const int MaxCacheEntries = 500;

    public RoutesController(IHttpClientFactory http, ILogger<RoutesController> logger)
    {
        _http = http;
        _logger = logger;
    }

    /// <summary>Ket qua tra ve cho ung dung.</summary>
    /// <param name="DistanceMeters">Quang duong theo duong bo (met).</param>
    /// <param name="DurationSeconds">Thoi gian di chuyen uoc tinh bang xe (giay).</param>
    /// <param name="Points">Cac diem cua tuyen duong, moi diem la [vi do, kinh do].</param>
    public sealed record RouteDto(double DistanceMeters, double DurationSeconds, IReadOnlyList<double[]> Points);

    /// <summary>
    /// Tuyen duong tu (fromLat, fromLng) toi (toLat, toLng).
    /// Vi du: GET /api/routes?fromLat=10.77&amp;fromLng=106.66&amp;toLat=10.757&amp;toLng=106.659
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<RouteDto>> Get(
        [FromQuery] double fromLat, [FromQuery] double fromLng,
        [FromQuery] double toLat, [FromQuery] double toLng,
        CancellationToken ct)
    {
        if (!InVietnam(fromLat, fromLng) || !InVietnam(toLat, toLng))
            return BadRequest(new { message = "Tọa độ không nằm trong lãnh thổ Việt Nam." });

        // Lam tron 5 chu so (khoang 1 m) de cung mot cap diem dung chung luu dem
        string key = string.Join(",",
            R(fromLat), R(fromLng), R(toLat), R(toLng));

        if (Cache.TryGetValue(key, out var hit) && DateTimeOffset.UtcNow - hit.At < CacheLifetime)
            return Ok(hit.Route);

        // OSRM nhan toa do theo thu tu KINH DO truoc, VI DO sau
        string path = string.Create(CultureInfo.InvariantCulture,
            $"route/v1/driving/{fromLng},{fromLat};{toLng},{toLat}?overview=full&geometries=geojson");

        try
        {
            var client = _http.CreateClient("osrm");
            using var res = await client.GetAsync(path, ct);

            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("OSRM tra ve {Status} cho {Key}", (int)res.StatusCode, key);
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "Không lấy được tuyến đường." });
            }

            await using var stream = await res.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            if (!root.TryGetProperty("code", out var code) || code.GetString() != "Ok"
                || !root.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "Không tìm thấy tuyến đường giữa hai điểm." });
            }

            var route = routes[0];
            double distance = route.GetProperty("distance").GetDouble();
            double duration = route.GetProperty("duration").GetDouble();

            // GeoJSON luu [kinh do, vi do] -> doi thanh [vi do, kinh do] cho flutter_map
            var points = new List<double[]>();
            foreach (var c in route.GetProperty("geometry").GetProperty("coordinates").EnumerateArray())
                points.Add(new[] { c[1].GetDouble(), c[0].GetDouble() });

            var dto = new RouteDto(distance, duration, points);

            if (Cache.Count >= MaxCacheEntries) Cache.Clear();
            Cache[key] = (DateTimeOffset.UtcNow, dto);

            return Ok(dto);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                  or KeyNotFoundException or InvalidOperationException)
        {
            // Mat mang, het thoi gian cho, hoac du lieu tra ve sai dang
            _logger.LogWarning(e, "Khong lay duoc tuyen duong {Key}", key);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Không lấy được tuyến đường." });
        }
    }

    private static bool InVietnam(double lat, double lng)
        => lat is >= 8 and <= 24 && lng is >= 102 and <= 110;

    private static string R(double v) => Math.Round(v, 5).ToString(CultureInfo.InvariantCulture);
}
