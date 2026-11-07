using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// TIM DIA CHI -> TOA DO (geocoding) qua Nominatim cua OpenStreetMap
//
// Di qua backend giong anh nen ban do: may ao chi can goi duoc backend,
// khong phu thuoc DNS cua may ao.
//
// Chinh sach su dung Nominatim (ban mien phi):
//   - Toi da 1 yeu cau moi giay  -> khoa toan cuc, cach nhau >= 1 giay
//   - Phai co User-Agent ro rang -> dung lai HttpClient "osm"
//   - KHONG goi theo tung phim go -> app chi tim khi bam nut / Enter
//   - Nen luu ket qua            -> bo nho dem trong tien trinh
//
// Mo khong can dang nhap vi man dang ky cung dung (luc do chua co token).
// Chi tim trong Viet Nam, toi da 5 ket qua.
//
// App gui kem tam ban do dang xem (lat, lng). Backend dung no lam
// "viewbox" ~50 km de UU TIEN ket qua gan do (bounded=0: van tra ket qua
// o xa neu gan khong co). Khong co buoc nay, go "Dien Bien Phu" se ra
// thanh pho Dien Bien Phu o Tay Bac thay vi con duong o TP.HCM.
// =====================================================================

[ApiController]
[Route("api/geocode")]
[AllowAnonymous]
public sealed class GeocodeController : ControllerBase
{
    private const string NominatimUrl = "https://nominatim.openstreetmap.org/search";
    private const int MaxCacheEntries = 500;

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _lastCallUtc = DateTime.MinValue;

    private static readonly ConcurrentDictionary<string, List<GeocodeResultDto>> Cache = new();

    private readonly IHttpClientFactory _http;
    private readonly ILogger<GeocodeController> _logger;

    public GeocodeController(IHttpClientFactory http, ILogger<GeocodeController> logger)
    {
        _http = http;
        _logger = logger;
    }

    [HttpGet("search")]
    public async Task<ActionResult<List<GeocodeResultDto>>> Search(
        [FromQuery] string q,
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        CancellationToken ct)
    {
        var query = (q ?? string.Empty).Trim();
        if (query.Length < 3 || query.Length > 200)
            return BadRequest(new { message = "Nhap it nhat 3 ky tu de tim." });

        var url = $"{NominatimUrl}?format=jsonv2&countrycodes=vn&limit=5"
                + $"&accept-language=vi&q={Uri.EscapeDataString(query)}";

        // Lam tron tam ve 0,1 do (~11 km) de bo nho dem van trung khi
        // nguoi dung keo ban do mot chut.
        string area = "all";
        if (lat is { } la && lng is { } lo && la is >= 8 and <= 24 && lo is >= 102 and <= 110)
        {
            double cla = Math.Round(la, 1), clo = Math.Round(lo, 1);
            area = $"{cla:F1},{clo:F1}";

            // viewbox = trai,tren,phai,duoi (kinh do, vi do)
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            url += "&bounded=0&viewbox="
                 + string.Join(',',
                     (clo - 0.25).ToString(inv), (cla + 0.25).ToString(inv),
                     (clo + 0.25).ToString(inv), (cla - 0.25).ToString(inv));
        }

        var key = $"{area}|{query.ToLowerInvariant()}";
        if (Cache.TryGetValue(key, out var cached)) return Ok(cached);

        List<GeocodeResultDto> results;

        await Gate.WaitAsync(ct);
        try
        {
            // Giu khoang cach toi thieu 1 giay giua hai lan goi Nominatim
            var wait = _lastCallUtc.AddSeconds(1) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);

            // Dung lai client "osm" vi da co User-Agent. Truyen URL tuyet doi
            // nen BaseAddress cua client (may chu anh nen) khong anh huong.
            var client = _http.CreateClient("osm");
            using var res = await client.GetAsync(url, ct);
            _lastCallUtc = DateTime.UtcNow;

            if (!res.IsSuccessStatusCode)
            {
                _logger.LogWarning("Nominatim tra ve {Status} cho '{Query}'", res.StatusCode, query);
                return StatusCode(503, new { message = "Dich vu tim dia chi tam thoi khong dung duoc." });
            }

            await using var stream = await res.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            results = doc.RootElement.EnumerateArray()
                .Select(e => new GeocodeResultDto
                {
                    DisplayName = e.GetProperty("display_name").GetString() ?? string.Empty,
                    // Nominatim tra lat / lon dang chuoi
                    Latitude = double.Parse(e.GetProperty("lat").GetString()!,
                        System.Globalization.CultureInfo.InvariantCulture),
                    Longitude = double.Parse(e.GetProperty("lon").GetString()!,
                        System.Globalization.CultureInfo.InvariantCulture)
                })
                .ToList();
        }
        catch (HttpRequestException e)
        {
            _logger.LogWarning(e, "Khong goi duoc Nominatim");
            return StatusCode(503, new { message = "Khong ket noi duoc dich vu tim dia chi." });
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return StatusCode(503, new { message = "Dich vu tim dia chi phan hoi qua cham." });
        }
        finally
        {
            Gate.Release();
        }

        if (Cache.Count >= MaxCacheEntries) Cache.Clear();
        Cache[key] = results;

        return Ok(results);
    }
}

public sealed class GeocodeResultDto
{
    public string DisplayName { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}