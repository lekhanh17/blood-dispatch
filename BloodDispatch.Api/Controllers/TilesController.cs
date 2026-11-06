using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// TRUNG GIAN ANH NEN BAN DO
//
// Ung dung khong tai anh truc tiep tu tile.openstreetmap.org nua, ma xin
// qua backend. Backend tai ve tu OpenStreetMap, LUU XUONG O DIA, roi tra
// lai cho ung dung.
//
// Ba ly do:
//   1. Thiet bi chi can goi duoc backend la co ban do - khong phu thuoc
//      DNS cua may ao hay mang cua dien thoai.
//   2. Anh da tai duoc giu lai tren dia. Khu vuc nao da xem mot lan thi
//      lan sau hien duoc ca khi khong co Internet.
//   3. Ton trong chinh sach su dung cua OpenStreetMap: co User-Agent ro
//      rang, va moi o anh chi tai mot lan thay vi moi thiet bi tai rieng.
//
// Endpoint de mo khong can dang nhap vi widget anh cua flutter_map khong
// gui kem token. Tham so bi gioi han chat che trong toa do o anh hop le,
// nen khong the dung no de goi toi dia chi tuy y.
// =====================================================================

[ApiController]
[Route("tiles")]
[AllowAnonymous]
public sealed class TilesController : ControllerBase
{
    private readonly IHttpClientFactory _http;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<TilesController> _logger;

    public TilesController(
        IHttpClientFactory http,
        IWebHostEnvironment env,
        ILogger<TilesController> logger)
    {
        _http = http;
        _env = env;
        _logger = logger;
    }

    [HttpGet("{z:int}/{x:int}/{y:int}.png")]
    public async Task<IActionResult> Get(int z, int x, int y, CancellationToken ct)
    {
        // Muc phong 0-19; o so x, y nam trong khoang [0, 2^z)
        if (z is < 0 or > 19) return BadRequest();
        int max = 1 << z;
        if (x < 0 || x >= max || y < 0 || y >= max) return BadRequest();

        var folder = Path.Combine(_env.ContentRootPath, "tile-cache", z.ToString(), x.ToString());
        var file = Path.Combine(folder, $"{y}.png");

        if (System.IO.File.Exists(file))
        {
            AllowClientCache();
            return PhysicalFile(file, "image/png");
        }

        try
        {
            var client = _http.CreateClient("osm");
            using var res = await client.GetAsync($"{z}/{x}/{y}.png", ct);

            if (!res.IsSuccessStatusCode)
                return StatusCode((int)res.StatusCode);

            var bytes = await res.Content.ReadAsByteArrayAsync(ct);

            Directory.CreateDirectory(folder);
            await System.IO.File.WriteAllBytesAsync(file, bytes, ct);

            AllowClientCache();
            return File(bytes, "image/png");
        }
        catch (HttpRequestException e)
        {
            // Mat mang va chua co ban luu thi chiu - tra 503 de ung dung
            // hien o trong thay vi treo cho
            _logger.LogWarning(e, "Khong tai duoc o anh {Z}/{X}/{Y}", z, x, y);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>
    /// Cho phep trinh duyet va ung dung giu anh 7 ngay. CHI goi khi da co
    /// anh that: neu dat cho ca phan hoi loi, may khach se nho luon cai loi
    /// do suot 7 ngay va khong hoi lai may chu nua.
    /// </summary>
    private void AllowClientCache()
        => Response.Headers.CacheControl = "public,max-age=604800";
}