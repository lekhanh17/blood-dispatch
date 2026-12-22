using System.Security.Claims;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// Tinh nang C - dang ky hien chu dong.
//   Nguoi hien : /api/offers/eligibility, /api/offers/mine, POST /api/offers,
//                POST /api/offers/{id}/cancel
//   Benh vien  : /api/offers/inbox, POST .../accept | decline | complete | no-show
// Loi nghiep vu: 400 du lieu sai, 404 khong thay (hoac cua benh vien khac),
// 409 khong con dung trang thai / khong du dieu kien.
// =====================================================================

[ApiController]
[Route("api/offers")]
[Authorize]
public sealed class OffersController : ControllerBase
{
    private readonly OfferService _offers;

    public OffersController(OfferService offers) => _offers = offers;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private bool IsAdmin => User.IsInRole("Admin");

    private Guid? HospitalScope =>
        Guid.TryParse(User.FindFirst("hospitalId")?.Value, out var h) ? h : null;

    private async Task<ActionResult<T>> Run<T>(Func<Task<T>> work)
    {
        try
        {
            return Ok(await work());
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

    // ---------------------------------------------------------------
    // Nguoi hien
    // ---------------------------------------------------------------

    [HttpGet("eligibility")]
    public Task<ActionResult<OfferEligibilityDto>> Eligibility(CancellationToken ct) =>
        UserId is { } u
            ? Run(() => _offers.EligibilityAsync(u, ct))
            : Task.FromResult<ActionResult<OfferEligibilityDto>>(Unauthorized());

    [HttpGet("mine")]
    public Task<ActionResult<List<MyOfferDto>>> Mine(CancellationToken ct) =>
        UserId is { } u
            ? Run(() => _offers.MineAsync(u, ct))
            : Task.FromResult<ActionResult<List<MyOfferDto>>>(Unauthorized());

    [HttpPost]
    public Task<ActionResult<MyOfferDto>> Create([FromBody] CreateOfferDto dto, CancellationToken ct) =>
        UserId is { } u
            ? Run(() => _offers.CreateAsync(u, dto, ct))
            : Task.FromResult<ActionResult<MyOfferDto>>(Unauthorized());

    [HttpPost("{id:guid}/cancel")]
    public Task<ActionResult<MyOfferDto>> Cancel(Guid id, CancellationToken ct) =>
        UserId is { } u
            ? Run(() => _offers.CancelByDonorAsync(u, id, ct))
            : Task.FromResult<ActionResult<MyOfferDto>>(Unauthorized());

    // ---------------------------------------------------------------
    // Benh vien (dieu phoi vien chi thay dang ky cua benh vien minh)
    // ---------------------------------------------------------------

    /// <summary>Null = khong duoc xem (dieu phoi vien chua gan benh vien).</summary>
    private bool TryScope(out Guid? scope)
    {
        scope = IsAdmin ? null : HospitalScope;
        return IsAdmin || HospitalScope is not null;
    }

    [HttpGet("inbox")]
    [Authorize(Roles = "Dispatcher,Admin")]
    public Task<ActionResult<List<InboxOfferDto>>> Inbox(CancellationToken ct) =>
        TryScope(out var scope)
            ? Run(() => _offers.InboxAsync(scope, ct))
            : Task.FromResult<ActionResult<List<InboxOfferDto>>>(NotFound(new { message = "Tai khoan chua gan benh vien." }));

    [HttpPost("{id:guid}/accept")]
    [Authorize(Roles = "Dispatcher,Admin")]
    public Task<ActionResult<OfferActionResultDto>> Accept(Guid id, [FromBody] AcceptOfferDto dto, CancellationToken ct) =>
        TryScope(out var scope)
            ? Run(() => _offers.AcceptAsync(id, scope, dto.ScheduledAt, UserId, ct))
            : NotAssigned();

    [HttpPost("{id:guid}/decline")]
    [Authorize(Roles = "Dispatcher,Admin")]
    public Task<ActionResult<OfferActionResultDto>> Decline(Guid id, [FromBody] DeclineOfferDto dto, CancellationToken ct) =>
        TryScope(out var scope)
            ? Run(() => _offers.DeclineAsync(id, scope, dto.ReasonCode, UserId, ct))
            : NotAssigned();

    [HttpPost("{id:guid}/complete")]
    [Authorize(Roles = "Dispatcher,Admin")]
    public Task<ActionResult<OfferActionResultDto>> Complete(Guid id, [FromBody] CompleteOfferDto dto, CancellationToken ct) =>
        TryScope(out var scope)
            ? Run(() => _offers.CompleteAsync(id, scope, dto.BloodRequestId, UserId, ct))
            : NotAssigned();

    [HttpPost("{id:guid}/no-show")]
    [Authorize(Roles = "Dispatcher,Admin")]
    public Task<ActionResult<OfferActionResultDto>> NoShow(Guid id, CancellationToken ct) =>
        TryScope(out var scope)
            ? Run(() => _offers.NoShowAsync(id, scope, ct))
            : NotAssigned();

    /// <summary>Ly do tu choi de app hien nut chon.</summary>
    [HttpGet("decline-reasons")]
    [Authorize(Roles = "Dispatcher,Admin")]
    public ActionResult<IEnumerable<OfferRules.Reason>> DeclineReasons() => Ok(OfferRules.DeclineReasons);

    private Task<ActionResult<OfferActionResultDto>> NotAssigned() =>
        Task.FromResult<ActionResult<OfferActionResultDto>>(NotFound(new { message = "Khong tim thay dang ky nay." }));
}
