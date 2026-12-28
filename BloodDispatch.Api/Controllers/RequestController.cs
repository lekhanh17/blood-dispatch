using System.Security.Claims;
using System.Text.Json;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// Controller chi lam ba viec: nhan HTTP, kiem tra dau vao va pham vi,
// roi uy quyen xuong DispatchService. Khong co logic nghiep vu o day.
//
// PHAN QUYEN HAI TANG:
//   Tang 1 - vai tro : chi Dispatcher va Admin vao duoc controller nay.
//   Tang 2 - pham vi : Dispatcher chi thao tac tren benh vien minh truc
//                      thuoc. Admin khong bi gioi han.
// =====================================================================

[ApiController]
[Route("api/requests")]
[Authorize(Roles = "Dispatcher,Admin")]
public sealed class RequestsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DispatchService _dispatch;
    private readonly DirectContactOptions _contact;

    public RequestsController(
        AppDbContext db,
        DispatchService dispatch,
        IOptions<DirectContactOptions>? contact = null)
    {
        _db = db;
        _dispatch = dispatch;
        // Khong truyen (test cu) = mac dinh 5 phut.
        _contact = contact?.Value ?? new DirectContactOptions();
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

    /// <summary>He thong goi nguoi KHAN CAP; man tao yeu cau chi cho chon 1-12 gio.</summary>
    private const int MaxDeadlineDays = 30;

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
                    message = "Chỉ được tạo yêu cầu máu cho bệnh viện mình trực thuộc."
                });
        }

        if (dto.UnitsNeeded is < 1 or > 20)
            return BadRequest(new { message = "Số đơn vị máu phải từ 1 đến 20." });

        if (ProfileRules.BloodProblem(dto.BloodGroup, dto.RhFactor) is { } bloodProblem)
            return BadRequest(new { message = bloodProblem });

        if (!Enum.IsDefined(dto.Component))
            return BadRequest(new { message = "Chế phẩm không hợp lệ." });

        if (!Enum.IsDefined(dto.Priority))
            return BadRequest(new { message = "Mức ưu tiên không hợp lệ." });

        if (dto.Deadline <= DateTimeOffset.Now)
            return BadRequest(new { message = "Hạn chót phải ở tương lai." });
        if (dto.Deadline > DateTimeOffset.Now.AddDays(MaxDeadlineDays))
            return BadRequest(new { message = $"Hạn chót không được quá {MaxDeadlineDays} ngày." });

        var hospitalExists = await _db.Hospitals.AnyAsync(h => h.Id == dto.HospitalId, ct);
        if (!hospitalExists)
            return BadRequest(new { message = "Không tìm thấy bệnh viện." });

        var request = new BloodRequest
        {
            Id = Guid.NewGuid(),
            HospitalId = dto.HospitalId,
            BloodGroup = dto.BloodGroup,
            RhFactor = dto.RhFactor,
            Component = dto.Component,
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

    /// <summary>
    /// Chi tiet day du: tien do thu mau, lich su cac dot goi, trang thai
    /// tung loi goi, va bon thanh phan chi phi lay tu ban ghi quyet dinh.
    /// </summary>
    [HttpGet("{id:guid}/detail")]
    public async Task<ActionResult<RequestDetailDto>> GetDetail(Guid id, CancellationToken ct)
    {
        if (!await CanAccessAsync(id, ct)) return NotFoundRequest(id);

        // Quan tri vien khong bi gioi han benh vien nen di qua duoc CanAccessAsync
        // ca khi yeu cau khong ton tai.
        BloodRequestDto summary;
        try { summary = await _dispatch.GetRequestAsync(id, ct); }
        catch (KeyNotFoundException) { return NotFoundRequest(id); }

        var rows = await _db.CallRounds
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
                Payload = r.DecisionLog != null ? r.DecisionLog.PayloadJson : null,
                Calls = r.Calls
                    .OrderByDescending(c => c.PredictedProbability)
                    .Select(c => new
                    {
                        c.Id,
                        c.DonorId,
                        c.SentAt,
                        c.ExpiresAt,
                        c.RespondedAt,
                        c.ResponseStatus,
                        c.CancelReason,
                        c.CancelledAt,
                        c.EtaAt,
                        c.LastContactAt,
                        c.LastContactChannel,
                        c.LastContactByUserId,
                        // Chi lay co "can luu y", KHONG lay cau tra loi: chi
                        // tiet suc khoe chi hien o man hinh quet QR tai cho.
                        PreFlagged = c.PreScreening != null ? (bool?)c.PreScreening.Flagged : null,
                        c.DistanceMeters,
                        c.TravelTimeMinutes,
                        c.PredictedProbability,
                        c.Score,
                        Group = c.Donor.BloodGroup,
                        Rh = c.Donor.RhFactor,
                        GroupVerified = c.Donor.BloodGroupVerifiedAt != null
                    })
                    .ToList()
            })
            .ToListAsync(ct);

        // Danh tinh that chi lo ra voi nguoi da nhan loi: dieu phoi vien can
        // ten va so dien thoai de lien lac, don tiep va xac nhan tai benh vien.
        // Nguoi dang cho tra loi: chi can biet co lien he truc tiep duoc
        // khong (dong y + so dien thoai) - so cua ho KHONG gui ve o day.
        var contactDonorIds = rows
            .SelectMany(r => r.Calls)
            .Where(c => DirectContactPolicy.IsVisibleStatus(c.ResponseStatus)
                        || c.ResponseStatus == CallResponseStatus.Pending)
            .Select(c => c.DonorId)
            .Distinct()
            .ToList();

        var contacts = new Dictionary<Guid, (string? Name, string? Phone, DateTimeOffset? ConsentAt)>();

        if (contactDonorIds.Count > 0)
        {
            var found = await (from d in _db.Donors
                               join u in _db.Users on d.UserId equals u.Id
                               where contactDonorIds.Contains(d.Id)
                               select new { d.Id, u.FullName, u.PhoneNumber, d.DirectContactConsentAt })
                              .ToListAsync(ct);

            foreach (var x in found)
                contacts[x.Id] = (x.FullName, x.PhoneNumber, x.DirectContactConsentAt);
        }

        // Ten dieu phoi vien da lien he gan nhat
        var contactorIds = rows.SelectMany(r => r.Calls)
            .Where(c => c.LastContactByUserId != null)
            .Select(c => c.LastContactByUserId!.Value)
            .Distinct()
            .ToList();
        var contactorNames = contactorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Users.Where(u => contactorIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        // Tinh nang B: lan hien cua yeu cau nay, theo nguoi hien (moi nguoi chi
        // duoc goi mot lan cho mot yeu cau nen nhieu nhat mot lan hien).
        var donations = (await _db.Donations
                .Where(d => d.BloodRequestId == id)
                .Select(d => new
                {
                    d.Id, d.DonorId, d.DonatedAt, d.TestedBloodGroup, d.TestedRhFactor, d.ExcludedFromRequest
                })
                .ToListAsync(ct))
            .GroupBy(d => d.DonorId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.DonatedAt).First());

        bool requestOpen = await _db.BloodRequests
            .AnyAsync(r => r.Id == id && r.Status == RequestStatus.Open, ct);
        var now = DateTimeOffset.Now;

        var rounds = new List<CallRoundDto>(rows.Count);

        foreach (var r in rows)
        {
            var decision = DecisionPayload.Parse(r.Payload);

            rounds.Add(new CallRoundDto
            {
                Id = r.Id,
                RoundNumber = r.RoundNumber,
                EscalationLevel = r.EscalationLevel,
                EscalationText = decision.EscalationText,
                CandidateCount = r.CandidateCount,
                SolverDurationMs = r.SolverDurationMs,
                SolverStatus = decision.SolverStatus,
                CreatedAt = r.CreatedAt,
                ExpectedUnits = decision.ExpectedUnits,
                RequiredExpectedUnits = decision.RequiredExpectedUnits,
                TotalCost = decision.TotalCost,
                // Nguoi da nhan loi trong dot nay: dang den + da hien
                AcceptedCount = r.Calls.Count(c =>
                    c.ResponseStatus is CallResponseStatus.Accepted or CallResponseStatus.Donated),
                Calls = r.Calls.Select(c =>
                {
                    var parts = decision.Terms.GetValueOrDefault(c.DonorId);
                    var who = contacts.TryGetValue(c.DonorId, out var w) ? w : default;
                    var contact = contacts.ContainsKey(c.DonorId)
                        ? DirectContactPolicy.Decide(c.ResponseStatus, requestOpen, c.SentAt, c.ExpiresAt,
                                                     who.ConsentAt, who.Phone, now, _contact.PendingDelay)
                        : new ContactDecision(ContactState.None, null);
                    // Nguoi da nhan loi: van lo ten ke ca khi khong co so (can de
                    // don tiep tai benh vien) - giong hanh vi truoc khi co tinh nang nay.
                    bool reveal = DirectContactPolicy.IsVisibleStatus(c.ResponseStatus)
                                  && contacts.ContainsKey(c.DonorId);
                    var donated = c.ResponseStatus == CallResponseStatus.Donated
                        ? donations.GetValueOrDefault(c.DonorId)
                        : null;

                    return new CallDto
                    {
                        Id = c.Id,
                        DonorId = c.DonorId,
                        DisplayName = MaskName(c.DonorId),
                        BloodGroupText =
                            c.Group + (c.Rh == RhFactor.Positive ? "+" : "-"),
                        Status = c.ResponseStatus.ToString(),
                        CancelReasonText = CallCancelReasons.Describe(c.CancelReason),
                        CancelledAt = c.CancelledAt,
                        ExpectedArrivalAt = c.ResponseStatus == CallResponseStatus.Accepted
                            ? ArrivalPrepService.ExpectedArrival(c.EtaAt, c.RespondedAt, c.TravelTimeMinutes)
                            : null,
                        EtaReportedByDonor = c.ResponseStatus == CallResponseStatus.Accepted && c.EtaAt is not null,
                        PreScreeningStatus = c.ResponseStatus != CallResponseStatus.Accepted || c.PreFlagged is null
                            ? null
                            : c.PreFlagged.Value ? "Flagged" : "Submitted",
                        ContactName = reveal ? who.Name : null,
                        ContactPhone = reveal ? who.Phone : null,
                        ContactState = contact.State.ToString(),
                        ContactAvailableAt = contact.AvailableAt,
                        LastContactAt = c.LastContactAt,
                        LastContactChannel = c.LastContactChannel?.ToString(),
                        LastContactByName = c.LastContactByUserId is { } by
                            ? contactorNames.GetValueOrDefault(by)
                            : null,
                        BloodGroupVerified = c.GroupVerified,
                        DonationId = donated is not null ? donated.Id : null,
                        TestedBloodGroupText = donated?.TestedBloodGroup is { } tg && donated.TestedRhFactor is { } tr
                            ? BloodTestService.Format(tg, tr)
                            : null,
                        ExcludedFromRequest = donated?.ExcludedFromRequest ?? false,
                        SentAt = c.SentAt,
                        ExpiresAt = c.ExpiresAt,
                        RespondedAt = c.RespondedAt,
                        DistanceKm = Math.Round(c.DistanceMeters / 1000.0, 2),
                        TravelTimeMinutes = c.TravelTimeMinutes,
                        PredictedProbability = (double)c.PredictedProbability,
                        Cost = (double)c.Score,
                        FatigueTerm = parts?.Fatigue ?? 0,
                        RarityTerm = parts?.Rarity ?? 0,
                        DistanceTerm = parts?.Distance ?? 0,
                        AvailabilityTerm = parts?.Availability ?? 0,
                        Reason = parts?.Explain
                    };
                }).ToList()
            });
        }

        var allCalls = rows.SelectMany(r => r.Calls).ToList();

        return Ok(new RequestDetailDto
        {
            Request = summary,
            PendingCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.Pending),
            AcceptedCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.Accepted),
            DonatedCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.Donated),
            NoShowCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.NoShow),
            DeclinedCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.Declined),
            ExpiredCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.Expired),
            CancelledCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.CancelledByDonor),
            HealthDeferredCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.HealthDeferred),
            ClosedOnTheWayCount =
                allCalls.Count(c => c.ResponseStatus == CallResponseStatus.RequestClosed),
            Rounds = rounds
        });
    }

    // =================================================================
    // XAC NHAN TAI BENH VIEN
    //
    // Nguoi hien bam "Dong y" chi la hua se den. Mau chi duoc tinh khi
    // dieu phoi vien xac nhan nguoi do da den va da hien that.
    // =================================================================

    /// <summary>Nguoi hien da den va da hien: cong don vi, bat dau tinh 84 ngay.</summary>
    [HttpPost("{id:guid}/calls/{callId:guid}/confirm-donation")]
    public async Task<ActionResult<BloodRequestDto>> ConfirmDonation(
        Guid id, Guid callId, CancellationToken ct)
    {
        if (!await CanAccessAsync(id, ct)) return NotFoundRequest(id);

        try
        {
            return Ok(await _dispatch.ConfirmDonationAsync(id, callId, ct));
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

    /// <summary>
    /// Dieu phoi vien bam Goi / SMS / Zalo voi nguoi da duoc chon. Tra ve so
    /// dien thoai de app mo ung dung tuong ung, va GHI LAI lan lien he nay
    /// (ai, luc nao, kenh nao). Luat lien he giong het man chi tiet
    /// (DirectContactPolicy): nguoi chua nhan loi phai da dong y va loi goi
    /// phai cho du lau.
    /// </summary>
    [HttpPost("{id:guid}/calls/{callId:guid}/contact")]
    public async Task<ActionResult<DirectContactResultDto>> LogContact(
        Guid id, Guid callId, [FromBody] LogContactDto dto, CancellationToken ct)
    {
        if (!await CanAccessAsync(id, ct)) return NotFoundRequest(id);
        if (!Enum.IsDefined(dto.Channel))
            return BadRequest(new { message = "Kênh liên hệ không hợp lệ." });

        var row = await (from c in _db.Calls
                         where c.Id == callId && c.CallRound.BloodRequestId == id
                         join d in _db.Donors on c.DonorId equals d.Id
                         join u in _db.Users on d.UserId equals u.Id
                         select new
                         {
                             Call = c,
                             d.DirectContactConsentAt,
                             u.FullName,
                             u.PhoneNumber,
                             Open = c.CallRound.BloodRequest.Status == RequestStatus.Open
                         })
                        .FirstOrDefaultAsync(ct);

        if (row is null)
            return NotFound(new { message = "Không tìm thấy lời gọi này trong yêu cầu." });

        var now = DateTimeOffset.Now;
        var decision = DirectContactPolicy.Decide(
            row.Call.ResponseStatus, row.Open, row.Call.SentAt, row.Call.ExpiresAt,
            row.DirectContactConsentAt, row.PhoneNumber, now, _contact.PendingDelay);

        if (!decision.CanContact)
        {
            string message = decision.State switch
            {
                ContactState.Waiting =>
                    $"Chờ thông báo trong app thêm một chút: liên hệ trực tiếp được từ {decision.AvailableAt!.Value.ToLocalTime():HH:mm}.",
                ContactState.NoConsent => "Người hiến chưa đồng ý cho liên hệ trực tiếp.",
                ContactState.NoPhone => "Tài khoản này chưa có số điện thoại.",
                _ => "Lời gọi này không còn liên hệ trực tiếp được."
            };
            return Conflict(new { message, state = decision.State.ToString(), availableAt = decision.AvailableAt });
        }

        row.Call.LastContactAt = now;
        row.Call.LastContactChannel = dto.Channel;
        var me = GetCurrentUserId();
        row.Call.LastContactByUserId = me == Guid.Empty ? null : me;

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (DbWriteConflicts.IsWriteConflict(e))
        {
            // Nguoi hien vua tra loi / loi goi vua doi trang thai: tai lai de xem.
            return Conflict(new { message = "Lời gọi vừa thay đổi trạng thái, hãy tải lại màn hình." });
        }

        return Ok(new DirectContactResultDto
        {
            Phone = row.PhoneNumber!.Trim(),
            Name = row.FullName,
            Channel = dto.Channel,
            ContactedAt = now
        });
    }

    /// <summary>Nguoi da nhan loi nhung khong den: tra lai so don vi con thieu.</summary>
    [HttpPost("{id:guid}/calls/{callId:guid}/no-show")]
    public async Task<ActionResult<BloodRequestDto>> MarkNoShow(
        Guid id, Guid callId, CancellationToken ct)
    {
        if (!await CanAccessAsync(id, ct)) return NotFoundRequest(id);

        try
        {
            return Ok(await _dispatch.MarkNoShowAsync(id, callId, ct));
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
    // Doc ban ghi quyet dinh
    // =================================================================

    private sealed record CostParts(
        double Fatigue, double Rarity, double Distance,
        double Availability, string? Explain);

    private sealed class DecisionPayload
    {
        public string SolverStatus { get; init; } = string.Empty;
        public string EscalationText { get; init; } = string.Empty;
        public double ExpectedUnits { get; init; }
        public double RequiredExpectedUnits { get; init; }
        public double TotalCost { get; init; }
        public Dictionary<Guid, CostParts> Terms { get; init; } = new();

        /// <summary>
        /// Doc JSON do DispatchService ghi luc dieu phoi. Khong nem ngoai le:
        /// ban ghi hong hoac thieu thi tra ve ban rong, man hinh van hien
        /// duoc phan con lai thay vi chet ca trang.
        /// </summary>
        public static DecisionPayload Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new DecisionPayload();

            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var terms = new Dictionary<Guid, CostParts>();

                if (root.TryGetProperty("selected", out var selected)
                    && selected.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in selected.EnumerateArray())
                    {
                        if (!item.TryGetProperty("donorId", out var idEl)) continue;
                        if (!Guid.TryParse(idEl.GetString(), out var donorId)) continue;

                        terms[donorId] = new CostParts(
                            Num(item, "fatigueTerm"),
                            Num(item, "rarityTerm"),
                            Num(item, "distanceTerm"),
                            Num(item, "availabilityTerm"),
                            Str(item, "explain"));
                    }
                }

                return new DecisionPayload
                {
                    SolverStatus = Str(root, "solverStatus") ?? string.Empty,
                    EscalationText = Str(root, "escalationText") ?? string.Empty,
                    ExpectedUnits = Num(root, "expectedUnits"),
                    RequiredExpectedUnits = Num(root, "requiredExpectedUnits"),
                    TotalCost = Num(root, "totalCost"),
                    Terms = terms
                };
            }
            catch (JsonException)
            {
                return new DecisionPayload();
            }
        }

        private static double Num(JsonElement e, string name)
            => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
                ? v.GetDouble()
                : 0;

        private static string? Str(JsonElement e, string name)
            => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
    }

    private static string MaskName(Guid donorId)
        => "ND-" + donorId.ToString()[..8].ToUpperInvariant();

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
    /// ke xau do duoc benh vien nao dang co ca kho mau.
    /// </summary>
    private ActionResult NotFoundRequest(Guid id)
        => NotFound(new { message = $"Không tìm thấy yêu cầu {id}" });

    private ActionResult NoHospitalAssigned()
        => StatusCode(StatusCodes.Status403Forbidden, new
        {
            message = "Tài khoản điều phối viên này chưa được gán bệnh viện. "
                    + "Liên hệ quản trị viên để được phân công."
        });

    private Guid GetCurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : Guid.Empty;
    }
}