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
// Endpoint cho phia NGUOI HIEN: xem loi goi dang cho, lich su, phan hoi.
//
// Danh tinh luon lay tu token, khong nhan donorId qua duong dan URL -
// neu khong, ai cung xem duoc loi goi cua nguoi khac chi can biet ma
// (lo hong IDOR).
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
    /// <summary>
    /// Loi goi dang cho phan hoi cua chinh nguoi dang dang nhap.
    /// Chi lay loi goi con han VA yeu cau mau con mo: yeu cau da du mau
    /// thi khong hien nua, tranh nguoi hien dong y roi den noi moi biet
    /// benh vien khong can.
    ///
    /// HospitalLatitude / HospitalLongitude: toa do benh vien, ung dung
    /// CHI dung de ve duong di (nut "Chi duong"). Kieu geography luu
    /// Point(X = kinh do, Y = vi do).
    /// </summary>
    [HttpGet("pending")]
    public async Task<ActionResult<object>> GetPending(CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        var now = DateTimeOffset.Now;

        var calls = await _db.Calls
            .Where(c => c.DonorId == donorId
                     && c.ResponseStatus == CallResponseStatus.Pending
                     && c.ExpiresAt > now
                     && c.CallRound.BloodRequest.Status == RequestStatus.Open)
            .OrderBy(c => c.ExpiresAt)
            .Select(c => new
            {
                c.Id,
                RequestId = c.CallRound.BloodRequestId,
                HospitalName = c.CallRound.BloodRequest.Hospital.Name,
                HospitalAddress = c.CallRound.BloodRequest.Hospital.AddressText,
                HospitalPhone = c.CallRound.BloodRequest.Hospital.Phone,
                HospitalLatitude = (double?)c.CallRound.BloodRequest.Hospital.Location.Y,
                HospitalLongitude = (double?)c.CallRound.BloodRequest.Hospital.Location.X,
                BloodGroup = c.CallRound.BloodRequest.BloodGroup,
                RhFactor = c.CallRound.BloodRequest.RhFactor,
                // Muc 6.4: nguoi hien can biet la hien mau hay gan tach.
                Component = c.CallRound.BloodRequest.Component,
                Priority = c.CallRound.BloodRequest.Priority,
                Deadline = c.CallRound.BloodRequest.Deadline,
                UnitsStillNeeded = c.CallRound.BloodRequest.UnitsNeeded
                                 - c.CallRound.BloodRequest.UnitsFulfilled,
                DistanceKm = c.DistanceMeters / 1000.0,
                c.TravelTimeMinutes,
                c.SentAt,
                c.ExpiresAt
            })
            .ToListAsync(ct);

        return Ok(calls);
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Loi goi nguoi hien DA NHAN va dang tren duong den. Truoc day nhan
    /// loi xong la the bien mat khoi man Loi goi, nguoi hien khong con cho
    /// nao de xem lai dia chi, chi duong hay bao huy.
    ///
    /// Chi lay yeu cau con mo: yeu cau da du mau thi khong can den nua.
    /// Cung dang du lieu voi /pending de ung dung dung chung the hien thi
    /// va man chi duong.
    /// </summary>
    [HttpGet("active")]
    public async Task<ActionResult<object>> GetActive(CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        var calls = await _db.Calls
            .Where(c => c.DonorId == donorId
                     && c.ResponseStatus == CallResponseStatus.Accepted
                     && c.CallRound.BloodRequest.Status == RequestStatus.Open)
            .OrderBy(c => c.CallRound.BloodRequest.Deadline)
            .Select(c => new
            {
                c.Id,
                RequestId = c.CallRound.BloodRequestId,
                HospitalName = c.CallRound.BloodRequest.Hospital.Name,
                HospitalAddress = c.CallRound.BloodRequest.Hospital.AddressText,
                HospitalPhone = c.CallRound.BloodRequest.Hospital.Phone,
                HospitalLatitude = (double?)c.CallRound.BloodRequest.Hospital.Location.Y,
                HospitalLongitude = (double?)c.CallRound.BloodRequest.Hospital.Location.X,
                BloodGroup = c.CallRound.BloodRequest.BloodGroup,
                RhFactor = c.CallRound.BloodRequest.RhFactor,
                // Muc 6.4: nguoi hien can biet la hien mau hay gan tach.
                Component = c.CallRound.BloodRequest.Component,
                Priority = c.CallRound.BloodRequest.Priority,
                Deadline = c.CallRound.BloodRequest.Deadline,
                UnitsStillNeeded = c.CallRound.BloodRequest.UnitsNeeded
                                 - c.CallRound.BloodRequest.UnitsFulfilled,
                DistanceKm = c.DistanceMeters / 1000.0,
                c.TravelTimeMinutes,
                c.SentAt,
                c.ExpiresAt,
                c.RespondedAt,
                // Muc 6.9: gio den da bao va da khai phieu chua - de the
                // "dang den" hien dung trang thai sau khi mo lai ung dung.
                c.EtaAt,
                PreScreeningSubmittedAt = c.PreScreening != null
                    ? (DateTimeOffset?)c.PreScreening.SubmittedAt
                    : null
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
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        var history = await _db.Calls
            .Where(c => c.DonorId == donorId)
            .OrderByDescending(c => c.SentAt)
            .Take(50)
            .Select(c => new
            {
                c.Id,
                HospitalName = c.CallRound.BloodRequest.Hospital.Name,
                BloodGroup = c.CallRound.BloodRequest.BloodGroup,
                RhFactor = c.CallRound.BloodRequest.RhFactor,
                c.SentAt,
                c.RespondedAt,
                Status = c.ResponseStatus,
                RequestStatus = c.CallRound.BloodRequest.Status,
                DistanceKm = c.DistanceMeters / 1000.0
            })
            .ToListAsync(ct);

        return Ok(history);
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Cau hoi tu khai suc khoe hien truoc khi nguoi hien nhan loi.
    /// Danh sach nam o may chu (HealthScreening) de thoi gian tam hoan
    /// duoc ap dung o may chu, ung dung chi hien thi.
    /// </summary>
    [HttpGet("health-questions")]
    public ActionResult<List<HealthQuestionDto>> GetHealthQuestions()
        => Ok(HealthScreening.Questions.Select(q => new HealthQuestionDto
        {
            Id = q.Id,
            Text = q.Text,
            DeferralDays = q.DeferralDays,
            LegalReference = q.LegalReference
        }).ToList());

    // -----------------------------------------------------------------
    /// <summary>
    /// Nguoi hien bam Dong y hoac Tu choi. Dong y thi phai gui kem cau tra
    /// loi tu khai suc khoe (HealthYes, rong neu "Khong" het).
    /// </summary>
    [HttpPost("{id:guid}/respond")]
    public async Task<ActionResult<BloodRequestDto>> Respond(
        Guid id, [FromBody] RespondRequestDto dto, CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        if (dto.Accept && dto.HealthYes is null)
            return BadRequest(new { message = "Cần trả lời phần tự khai sức khỏe trước khi nhận lời." });

        try
        {
            return Ok(await _dispatch.RespondAsync(id, dto.Accept, donorId, dto.HealthYes, ct));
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
    /// <summary>Danh sach ly do huy de ung dung hien thanh nut chon.</summary>
    [HttpGet("cancel-reasons")]
    public ActionResult<List<CancelReasonDto>> GetCancelReasons()
        => Ok(CallCancelReasons.All
            .Select(r => new CancelReasonDto { Code = r.Code, Text = r.Text })
            .ToList());

    // -----------------------------------------------------------------
    /// <summary>
    /// Nguoi hien da nhan loi nhung bao truoc la khong den duoc. Chi chinh
    /// chu huy duoc, va chi khi loi goi dang o trang thai Da nhan loi.
    /// </summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<BloodRequestDto>> Cancel(
        Guid id, [FromBody] CancelCallRequestDto dto, CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        // Kiem tra o day de tra 400 ro rang, khong de ArgumentException roi
        // thanh loi 500 o tang duoi.
        if (!CallCancelReasons.IsValid(dto.Reason))
            return BadRequest(new { message = "Hãy chọn lý do hủy." });

        try
        {
            return Ok(await _dispatch.CancelByDonorAsync(id, donorId.Value, dto.Reason!, ct));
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

    // =================================================================
    // CHUAN BI DEN BENH VIEN (muc 6.9)
    // ArrivalPrepService lay qua [FromServices] thay vi them vao ham dung:
    // cac test dang tao CallsController voi hai tham so khong phai sua.
    // =================================================================

    /// <summary>Bo cau hoi phieu khai truoc.</summary>
    [HttpGet("prescreening-form")]
    public ActionResult<PreScreeningFormDto> GetPreScreeningForm()
        => Ok(ArrivalPrepService.GetForm());

    /// <summary>Phieu da khai cua minh cho loi goi nay. 204 = chua khai.</summary>
    [HttpGet("{id:guid}/prescreening")]
    public async Task<ActionResult<MyPreScreeningDto>> GetMyPreScreening(
        Guid id, [FromServices] ArrivalPrepService prep, CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        try
        {
            var mine = await prep.GetMineAsync(id, donorId.Value, ct);
            return mine is null ? NoContent() : Ok(mine);
        }
        catch (KeyNotFoundException e)
        {
            return NotFound(new { message = e.Message });
        }
    }

    /// <summary>Gui hoac sua phieu khai truoc. Chi khi dang "Da nhan loi".</summary>
    [HttpPut("{id:guid}/prescreening")]
    public async Task<ActionResult<PreScreeningResultDto>> SubmitPreScreening(
        Guid id, [FromBody] PreScreeningSubmitDto dto,
        [FromServices] ArrivalPrepService prep, CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        return await MapErrors(() => prep.SubmitPreScreeningAsync(id, donorId.Value, dto, ct));
    }

    /// <summary>Bao "con khoang N phut nua toi".</summary>
    [HttpPost("{id:guid}/eta")]
    public async Task<ActionResult<EtaResultDto>> SetEta(
        Guid id, [FromBody] SetEtaRequestDto dto,
        [FromServices] ArrivalPrepService prep, CancellationToken ct)
    {
        var donorId = await GetDonorIdAsync(ct);
        if (donorId is null)
            return NotFound(new { message = "Tài khoản này chưa có hồ sơ người hiến." });

        return await MapErrors(() => prep.SetEtaAsync(id, donorId.Value, dto.Minutes, ct));
    }

    /// <summary>Quy uoc loi chung cua ArrivalPrepService: 400 / 404 / 409.</summary>
    private async Task<ActionResult<T>> MapErrors<T>(Func<Task<T>> action)
    {
        try
        {
            return Ok(await action());
        }
        catch (ArgumentException e)
        {
            return BadRequest(new { message = e.Message });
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