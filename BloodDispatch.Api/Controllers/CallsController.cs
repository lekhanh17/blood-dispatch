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
// GHI CHU: dang de AllowAnonymous de kiem thu tren Swagger.
// Truoc khi bao ve phai doi thanh [Authorize] va kiem tra loi goi do
// co dung gui cho nguoi dang dang nhap hay khong.
// =====================================================================

[ApiController]
[Route("api/calls")]
[AllowAnonymous]
public sealed class CallsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DispatchService _dispatch;

    public CallsController(AppDbContext db, DispatchService dispatch)
    {
        _db = db;
        _dispatch = dispatch;
    }

    /// <summary>Cac loi goi dang cho phan hoi cua mot nguoi hien.</summary>
    [HttpGet("pending/{donorId:guid}")]
    public async Task<ActionResult<object>> GetPending(Guid donorId, CancellationToken ct)
    {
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
                BloodGroup = c.CallRound.BloodRequest.BloodGroup.ToString(),
                Rh = c.CallRound.BloodRequest.RhFactor.ToString(),
                Priority = c.CallRound.BloodRequest.Priority.ToString(),
                Deadline = c.CallRound.BloodRequest.Deadline,
                DistanceKm = c.DistanceMeters / 1000.0,
                c.TravelTimeMinutes,
                c.ExpiresAt
            })
            .ToListAsync(ct);

        return Ok(calls);
    }

    /// <summary>Nguoi hien bam Dong y hoac Tu choi.</summary>
    [HttpPost("{id:guid}/respond")]
    public async Task<ActionResult<BloodRequestDto>> Respond(
        Guid id, [FromBody] RespondDto dto, CancellationToken ct)
    {
        try
        {
            return Ok(await _dispatch.RespondAsync(id, dto.Accept, ct));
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
}