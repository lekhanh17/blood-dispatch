using System.Security.Claims;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// DANG KY THIET BI NHAN THONG BAO DAY
//
// Mot token FCM = mot ban cai app tren mot may. Tim theo token:
//   - da co nhung thuoc tai khoan khac -> chuyen sang tai khoan dang
//     dang nhap (dang xuat A, dang nhap B tren cung may thi may chi nhan
//     thong bao cua B)
//   - chua co -> them moi
// Dang xuat thi app goi /unregister de may khong nhan thong bao nua.
// =====================================================================

[ApiController]
[Route("api/devices")]
[Authorize]
public sealed class DevicesController : ControllerBase
{
    private readonly AppDbContext _db;

    public DevicesController(AppDbContext db) => _db = db;

    [HttpPost]
    public async Task<IActionResult> Register([FromBody] DeviceTokenDto dto, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();

        var token = (dto.FcmToken ?? string.Empty).Trim();
        if (token.Length is 0 or > 500 || dto.Platform is { Length: > 20 })
            return BadRequest(new { message = "FCM token không hợp lệ." });

        var device = await _db.Devices.FirstOrDefaultAsync(d => d.FcmToken == token, ct);

        if (device is null)
        {
            _db.Devices.Add(new Device
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                FcmToken = token,
                Platform = string.IsNullOrWhiteSpace(dto.Platform) ? "android" : dto.Platform.Trim(),
                LastSeenAt = DateTimeOffset.Now
            });
        }
        else
        {
            device.UserId = userId;
            device.LastSeenAt = DateTimeOffset.Now;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { message = "Đã đăng ký thiết bị." });
    }

    [HttpPost("unregister")]
    public async Task<IActionResult> Unregister([FromBody] DeviceTokenDto dto, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();

        var token = (dto.FcmToken ?? string.Empty).Trim();

        // Chi xoa token cua chinh minh
        await _db.Devices
            .Where(d => d.FcmToken == token && d.UserId == userId)
            .ExecuteDeleteAsync(ct);

        return Ok(new { message = "Đã hủy đăng ký thiết bị." });
    }

    private bool TryGetUserId(out Guid userId)
        => Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out userId);
}

public sealed class DeviceTokenDto
{
    public string? FcmToken { get; set; }
    public string? Platform { get; set; }
}