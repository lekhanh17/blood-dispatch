using System.Security.Claims;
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
// Controller chi lam ba viec: nhan HTTP, kiem tra dau vao va pham vi,
// roi uy quyen xuong DispatchService. Khong co logic nghiep vu o day.
//
// PHAN QUYEN HAI TANG:
//   Tang 1 - vai tro : chi Dispatcher va Admin vao duoc controller nay.
//   Tang 2 - pham vi : Dispatcher chi thao tac tren benh vien minh truc
//                      thuoc. Admin khong bi gioi han.
//
// Vi sao can tang 2? Chi kiem vai tro thi dieu phoi vien Cho Ray co the
// tao va dieu phoi yeu cau mau cho Quan y 175 - lam phien nguoi hien cua
// benh vien khac va lam sai lech ton kho cua ho.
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

    /// <summary>Danh sach yeu cau dang mo cua benh vien minh, sap theo han chot.</summary>
    [HttpGet]
    public async Task<ActionResult<List<BloodRequestDto>>> GetOpen(CancellationToken ct)
    {
        var query = _db.BloodRequests.Where(r => r.Status == RequestStatus.Open);

        if (!IsAdmin)
        {
            if (ScopedHospitalId is not { } mine) return NoHospitalAssigned();
            query = query.Where(r => r.HospitalId == mine);
        }

        var ids = await query.OrderBy(r => r.Deadline).Select(r => r.Id).ToListAsync(ct);

        var list = new List<BloodRequestDto>(ids.Count);
        foreach (var id in ids)
            list.Add(await _dispatch.GetRequestAsync(id, ct));

        return Ok(list);
    }

    /// <summary>Chi tiet mot yeu cau kem tien do goi.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BloodRequestDto>> GetById(Guid id, CancellationToken ct)
    {
        if (!await CanAccessAsync(id, ct)) return NotFoundRequest(id);

        try { return Ok(await _dispatch.GetRequestAsync(id, ct)); }
        catch (KeyNotFoundException e) { return NotFound(new { message = e.Message }); }
    }

    /// <summary>Dieu phoi vien tao yeu cau mau khan cap cho benh vien minh.</summary>
    [HttpPost]
    public async Task<ActionResult<BloodRequestDto>> Create(
        [FromBody] CreateRequestDto dto, CancellationToken ct)
    {
        if (!IsAdmin)
        {
            if (ScopedHospitalId is not { } mine) return NoHospitalAssigned();

            if (dto.HospitalId != mine)
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = "Chi duoc tao yeu cau mau cho benh vien minh truc thuoc."
                });
        }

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
        if (!await CanAccessAsync(id, ct)) return NotFoundRequest(id);

        try
        {
            // Khong kha thi KHONG phai loi he thong. Day la cau tra loi hop le:
            // he thong bao ro khong du nguoi, kem bang ly do, de dieu phoi vien
            // chuyen sang phuong an khac thay vi tiep tuc goi vo ich.
            return Ok(await _dispatch.DispatchAsync(id, ct));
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
        if (!await CanAccessAsync(id, ct)) return NotFoundRequest(id);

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

    // =================================================================
    // Kiem tra pham vi
    // =================================================================

    private bool IsAdmin => User.IsInRole("Admin");

    private Guid? ScopedHospitalId
    {
        get
        {
            var claim = User.FindFirst("hospitalId")?.Value;
            return Guid.TryParse(claim, out var id) ? id : null;
        }
    }

    /// <summary>Yeu cau nay co thuoc benh vien cua nguoi dang dang nhap khong.</summary>
    private async Task<bool> CanAccessAsync(Guid requestId, CancellationToken ct)
    {
        if (IsAdmin) return true;
        if (ScopedHospitalId is not { } mine) return false;

        return await _db.BloodRequests
            .AnyAsync(r => r.Id == requestId && r.HospitalId == mine, ct);
    }

    /// <summary>
    /// Yeu cau cua benh vien khac tra ve 404 chu khong phai 403.
    /// Noi "anh khong co quyen xem cai nay" la da xac nhan no ton tai -
    /// ke xau do duoc benh vien nao dang co ca kho mau. Cung nguyen tac
    /// voi loi goi khong phai cua minh ben CallsController.
    /// </summary>
    private ActionResult NotFoundRequest(Guid id)
        => NotFound(new { message = $"Khong tim thay yeu cau {id}" });

    private ActionResult NoHospitalAssigned()
        => StatusCode(StatusCodes.Status403Forbidden, new
        {
            message = "Tai khoan dieu phoi vien nay chua duoc gan benh vien. "
                    + "Lien he quan tri vien de duoc phan cong."
        });

    private Guid GetCurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : Guid.Empty;
    }
}