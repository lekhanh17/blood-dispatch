using System.Security.Claims;
using BloodDispatch.Api.Services;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// NGUOI HIEN DOI VI TRI NHA - PUT /api/donors/me/location
//
// Danh tinh lay tu token, khong nhan donorId qua URL (chong IDOR).
// Vi tri anh huong truc tiep den viec thuat toan co chon nguoi nay hay
// khong, nen kiem tra toa do giong luc dang ky.
// =====================================================================

[ApiController]
[Route("api/donors/me/location")]
[Authorize]
public sealed class DonorLocationController : ControllerBase
{
    /// <summary>SRID 4326 (WGS84) - phai khop du lieu seed va AuthController.</summary>
    private static readonly GeometryFactory Geo =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    private readonly AppDbContext _db;

    public DonorLocationController(AppDbContext db) => _db = db;

    [HttpPut]
    public async Task<IActionResult> Update(
        [FromBody] UpdateDonorLocationDto dto, CancellationToken ct)
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(claim, out var userId)) return Unauthorized();

        if (!ProfileRules.InVietnam(dto.Latitude, dto.Longitude))
            return BadRequest(new { message = "Tọa độ không nằm trong lãnh thổ Việt Nam." });

        var donor = await _db.Donors.FirstOrDefaultAsync(d => d.UserId == userId, ct);
        if (donor is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        // Coordinate nhan (X = kinh do, Y = vi do) - nguoc thu tu thuong noi
        donor.Location = Geo.CreatePoint(new Coordinate(dto.Longitude, dto.Latitude));
        donor.AddressText = ProfileRules.CleanAddress(dto.AddressText);
        donor.UpdatedAt = DateTimeOffset.Now;

        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "Đã cập nhật địa chỉ.",
            latitude = dto.Latitude,
            longitude = dto.Longitude,
            addressText = donor.AddressText
        });
    }
}

public sealed class UpdateDonorLocationDto
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string? AddressText { get; set; }
}