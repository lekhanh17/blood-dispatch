using System.Security.Claims;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// Endpoint cho phia NGUOI HIEN: xem loi goi dang cho va phan hoi.
//
// Da bo tham so donorId tren duong dan. Danh tinh lay tu token.
// Truoc day /api/calls/pending/{donorId} cho phep bat ky ai xem loi goi
// cua bat ky ai chi can biet ma - lo hong IDOR.
// =====================================================================

[ApiController]
[Route("api/calls")]
[Authorize]
public sealed class CallsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DispatchService _dispatch;

    public CallsController(AppDbContext db, DispatchService dispatch)
    {
        _db = db;
        _dispatch = dispatch;
    }

    // -----------------------------------------------------------------
    /// <summary>Cac loi goi dang cho phan hoi cua chinh nguoi dang dang nhap.</summary>
    [HttpGet("pending")]
    public async Task<ActionResult<object>> GetPending(CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tai khoan nay chua co ho so nguoi hien." });

        var now = DateTimeOffset.Now;

        var calls = await _db.Calls
            .Where(c => c.DonorId == donorId
                     && c.ResponseStatus == CallResponseStatus.Pending
                     && c.ExpiresAt > now)
            .OrderBy(c => c.ExpiresAt)
            .Select(c => new
            {
                c.Id,
                HospitalName = c.CallRound.BloodRequest.Hospital.Name,
                HospitalAddress = c.CallRound.BloodRequest.Hospital.AddressText,
                HospitalPhone = c.CallRound.BloodRequest.Hospital.Phone,
                BloodGroup = c.CallRound.BloodRequest.BloodGroup.ToString(),
                Rh = c.CallRound.BloodRequest.RhFactor.ToString(),
                Priority = c.CallRound.BloodRequest.Priority.ToString(),
                Deadline = c.CallRound.BloodRequest.Deadline,
                UnitsStillNeeded = c.CallRound.BloodRequest.UnitsNeeded
                                 - c.CallRound.BloodRequest.UnitsFulfilled,
                DistanceKm = c.DistanceMeters / 1000.0,
                c.TravelTimeMinutes,
                c.ExpiresAt
            })
            .ToListAsync(ct);

        return Ok(calls);
    }

    // -----------------------------------------------------------------
    /// <summary>Lich su loi goi da nhan cua chinh nguoi dang dang nhap.</summary>
    [HttpGet("history")]
    public async Task<ActionResult<object>> GetHistory(CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tai khoan nay chua co ho so nguoi hien." });

        var history = await _db.Calls
            .Where(c => c.DonorId == donorId)
            .OrderByDescending(c => c.SentAt)
            .Take(50)
            .Select(c => new
            {
                c.Id,
                HospitalName = c.CallRound.BloodRequest.Hospital.Name,
                c.SentAt,
                c.RespondedAt,
                Status = c.ResponseStatus.ToString(),
                DistanceKm = c.DistanceMeters / 1000.0
            })
            .ToListAsync(ct);

        return Ok(history);
    }

    // -----------------------------------------------------------------
    /// <summary>Nguoi hien bam Dong y hoac Tu choi.</summary>
    [HttpPost("{id:guid}/respond")]
    public async Task<ActionResult<BloodRequestDto>> Respond(
        Guid id, [FromBody] RespondDto dto, CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tai khoan nay chua co ho so nguoi hien." });

        try
        {
            return Ok(await _dispatch.RespondAsync(id, dto.Accept, donorId, ct));
        }
        catch (KeyNotFoundException e)
        {
            return NotFound(new { message = e.Message });
        }
        catch (InvalidOperationException e)
        {
            return Conflict(new { message = e.Message });
        }
    }

    // -----------------------------------------------------------------
    private async Task<Guid?> GetDonorIdAsync(CancellationToken ct)
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(claim, out var userId)) return null;

        return await _db.Donors
            .Where(d => d.UserId == userId)
            .Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(ct);
    }
}