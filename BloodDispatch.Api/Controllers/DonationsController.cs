using System.Security.Claims;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// Lan hien mau tai benh vien (tinh nang B: ghi ket qua xet nghiem nhom mau).
// =====================================================================

[ApiController]
[Route("api/donations")]
[Authorize(Roles = "Dispatcher,Admin")]
public sealed class DonationsController : ControllerBase
{
    private readonly BloodTestService _tests;

    public DonationsController(BloodTestService tests) => _tests = tests;

    /// <summary>
    /// Ghi nhom mau theo xet nghiem cua don vi mau nay. Chi dieu phoi vien
    /// cua benh vien noi hien (hoac quan tri vien) duoc ghi, va chi ghi mot lan.
    /// </summary>
    [HttpPost("{id:guid}/blood-test")]
    public async Task<ActionResult<BloodTestResultDto>> RecordBloodTest(
        Guid id, [FromBody] BloodTestDto dto, CancellationToken ct)
    {
        bool isAdmin = User.IsInRole("Admin");
        Guid? scope = Guid.TryParse(User.FindFirst("hospitalId")?.Value, out var h) ? h : null;

        // Dieu phoi vien chua gan benh vien: khong thay don vi nao.
        if (!isAdmin && scope is null)
            return NotFound(new { message = "Khong tim thay lan hien nay." });

        Guid? userId = Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var u) ? u : null;

        try
        {
            return Ok(await _tests.RecordAsync(id, dto.BloodGroup, dto.RhFactor,
                isAdmin ? null : scope, userId, ct));
        }
        catch (ArgumentException e)
        {
            return BadRequest(new { message = e.Message });
        }
        catch (KeyNotFoundException)
        {
            return NotFound(new { message = "Khong tim thay lan hien nay." });
        }
        catch (InvalidOperationException e)
        {
            return Conflict(new { message = e.Message });
        }
    }
}
