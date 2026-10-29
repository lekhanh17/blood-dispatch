using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// Controller chi lam ba viec: nhan HTTP, kiem tra dau vao, uy quyen
// xuong DispatchService. Khong co logic nghiep vu nao o day.
//
// GHI CHU: dang de AllowAnonymous de kiem thu tren Swagger.
// Truoc khi bao ve phai doi thanh [Authorize(Roles = "Dispatcher,Admin")].
// =====================================================================

[ApiController]
[Route("api/requests")]
[Authorize(Roles = "Dispatcher,Admin")]
public sealed class RequestsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DispatchService _dispatch;

    public RequestsController(AppDbContext db, DispatchService dispatch)
    {
        _db = db;
        _dispatch = dispatch;
    }

    /// <summary>Danh sach yeu cau dang mo, sap theo han chot gan nhat.</summary>
    [HttpGet]
    public async Task<ActionResult<List<BloodRequestDto>>> GetOpen(CancellationToken ct)
    {
        var ids = await _db.BloodRequests
            .Where(r => r.Status == RequestStatus.Open)
            .OrderBy(r => r.Deadline)
            .Select(r => r.Id)
            .ToListAsync(ct);

        var list = new List<BloodRequestDto>(ids.Count);
        foreach (var id in ids)
            list.Add(await _dispatch.GetRequestAsync(id, ct));

        return Ok(list);
    }

    /// <summary>Chi tiet mot yeu cau kem tien do goi.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BloodRequestDto>> GetById(Guid id, CancellationToken ct)
    {
        try { return Ok(await _dispatch.GetRequestAsync(id, ct)); }
        catch (KeyNotFoundException e) { return NotFound(new { message = e.Message }); }
    }

    /// <summary>Dieu phoi vien tao yeu cau mau khan cap.</summary>
    [HttpPost]
    public async Task<ActionResult<BloodRequestDto>> Create(
        [FromBody] CreateRequestDto dto, CancellationToken ct)
    {
        if (dto.UnitsNeeded is < 1 or > 20)
            return BadRequest(new { message = "So don vi mau phai tu 1 den 20." });

        if (dto.Deadline <= DateTimeOffset.Now)
            return BadRequest(new { message = "Han chot phai o tuong lai." });

        var hospitalExists = await _db.Hospitals.AnyAsync(h => h.Id == dto.HospitalId, ct);
        if (!hospitalExists)
            return BadRequest(new { message = "Khong tim thay benh vien." });

        var request = new BloodRequest
        {
            Id = Guid.NewGuid(),
            HospitalId = dto.HospitalId,
            BloodGroup = dto.BloodGroup,
            RhFactor = dto.RhFactor,
            UnitsNeeded = dto.UnitsNeeded,
            UnitsFulfilled = 0,
            Deadline = dto.Deadline,
            Priority = dto.Priority,
            Status = RequestStatus.Open,
            EscalationLevel = 0,
            CreatedByUserId = GetCurrentUserId(),
            CreatedAt = DateTimeOffset.Now
        };

        _db.BloodRequests.Add(request);
        await _db.SaveChangesAsync(ct);

        var result = await _dispatch.GetRequestAsync(request.Id, ct);
        return CreatedAtAction(nameof(GetById), new { id = request.Id }, result);
    }

    /// <summary>
    /// TRAI TIM CUA DO AN - chay bo giai CP-SAT, chon tap nguoi can goi,
    /// ghi lai quyet dinh, va gui thong bao.
    /// </summary>
    [HttpPost("{id:guid}/dispatch")]
    public async Task<ActionResult<DispatchResponseDto>> Dispatch(Guid id, CancellationToken ct)
    {
        try
        {
            var result = await _dispatch.DispatchAsync(id, ct);

            // Khong kha thi KHONG phai loi he thong. Day la cau tra loi hop le:
            // he thong bao ro khong du nguoi, kem bang ly do, de dieu phoi vien
            // chuyen sang phuong an khac thay vi tiep tuc goi vo ich.
            return Ok(result);
        }
        catch (KeyNotFoundException e)
        {
            return NotFound(new { message = e.Message });
        }
    }

    /// <summary>Lich su cac dot goi cua mot yeu cau, kem ban ghi quyet dinh.</summary>
    [HttpGet("{id:guid}/rounds")]
    public async Task<ActionResult<object>> GetRounds(Guid id, CancellationToken ct)
    {
        var rounds = await _db.CallRounds
            .Where(r => r.BloodRequestId == id)
            .OrderBy(r => r.RoundNumber)
            .Select(r => new
            {
                r.Id,
                r.RoundNumber,
                r.EscalationLevel,
                r.CandidateCount,
                r.SolverDurationMs,
                r.CreatedAt,
                CallCount = r.Calls.Count,
                AcceptedCount = r.Calls.Count(c => c.ResponseStatus == CallResponseStatus.Accepted),
                DecisionPayload = r.DecisionLog != null ? r.DecisionLog.PayloadJson : null
            })
            .ToListAsync(ct);

        return Ok(rounds);
    }

    // Tam thoi tra ve Guid rong khi chua bat xac thuc.
    // Khi bat [Authorize] thi doc tu claim NameIdentifier.
    private Guid GetCurrentUserId()
    {
        var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : Guid.Empty;
    }
}