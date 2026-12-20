using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// CHUAN BI DEN BENH VIEN (muc 6.9)
//
// Hai viec nguoi hien lam SAU khi da nhan loi, truoc khi den noi:
//   1. Khai truoc phieu ngan (PreScreeningForm) - nhan vien quet QR la
//      thay, khong phai hoi lai tung cau.
//   2. Bao gio den ("con khoang 15/30/45 phut") - dieu phoi vien biet ai
//      sap toi, ai co the tre han chot.
//
// Ca hai deu KHONG doi trang thai loi goi va khong anh huong bo giai. Neu
// cau tra loi cho thay co the khong dat kham, hoac gio den muon hon han
// chot, dieu phoi vien nhan thong bao de chu dong goi them nguoi du phong
// - dung tinh huong ca Cho Ray: 6 nguoi den, chi 3 nguoi dat.
//
// Tach khoi DispatchService vi khong lien quan toi bo giai, va de
// DispatchService (da kiem thu ky o 6.1 / 6.2) khong phai doi them.
// =====================================================================

public sealed class ArrivalPrepService
{
    public const int MinEtaMinutes = 1;
    public const int MaxEtaMinutes = 240;

    private readonly AppDbContext _db;
    private readonly INotificationSender _notifier;
    private readonly ILogger<ArrivalPrepService> _logger;

    public ArrivalPrepService(
        AppDbContext db, INotificationSender notifier, ILogger<ArrivalPrepService> logger)
    {
        _db = db;
        _notifier = notifier;
        _logger = logger;
    }

    /// <summary>
    /// Gio den du kien hien cho dieu phoi vien: gio nguoi hien tu bao neu co,
    /// khong thi uoc tinh = luc nhan loi + thoi gian di chuyen bo giai da tinh.
    /// Null khi chua co du lieu (chua nhan loi).
    /// </summary>
    public static DateTimeOffset? ExpectedArrival(
        DateTimeOffset? etaAt, DateTimeOffset? respondedAt, int travelTimeMinutes)
        => etaAt ?? respondedAt?.AddMinutes(Math.Max(0, travelTimeMinutes));

    /// <summary>Phieu luu trong CSDL -> dang nhan vien doc.</summary>
    public static PreScreeningStaffViewDto ToStaffView(string? answersJson, bool flagged, DateTimeOffset submittedAt)
        => new()
        {
            SubmittedAt = submittedAt,
            Flagged = flagged,
            Lines = PreScreeningForm.Describe(answersJson)
                .Select(l => new PreScreeningLineDto
                {
                    Question = l.Question,
                    Answer = l.Answer,
                    Concerning = l.Concerning
                })
                .ToList()
        };

    /// <summary>Bo cau hoi hien tai (khong gom co "can luu y").</summary>
    public static PreScreeningFormDto GetForm() => new()
    {
        Version = PreScreeningForm.Version,
        Questions = PreScreeningForm.Questions.Select(q => new PreScreeningQuestionDto
        {
            Id = q.Id,
            Text = q.Text,
            Kind = q.Kind.ToString(),
            Options = q.Options.Select(o => new PreScreeningOptionDto
            {
                Code = o.Code,
                Text = o.Text,
                Exclusive = o.Exclusive
            }).ToList()
        }).ToList(),
        ConsentText = PreScreeningForm.ConsentText,
        OfficialCommitments = PreScreeningForm.OfficialCommitments.ToList(),
        Source = PreScreeningForm.Source
    };

    // -----------------------------------------------------------------
    /// <summary>
    /// Gui (hoac gui lai) phieu khai truoc.
    /// ArgumentException -> 400, KeyNotFoundException -> 404,
    /// InvalidOperationException -> 409.
    /// </summary>
    public async Task<PreScreeningResultDto> SubmitPreScreeningAsync(
        Guid callId, Guid callerDonorId, PreScreeningSubmitDto dto, CancellationToken ct = default)
    {
        // Kiem tra dau vao truoc khi dung toi CSDL.
        if (!dto.Consent)
            throw new ArgumentException("Hay tich o xac nhan truoc khi gui phieu.");

        var error = PreScreeningForm.Validate(dto.Answers);
        if (error is not null) throw new ArgumentException(error);
        var answers = dto.Answers!;

        var call = await LoadLiveCallAsync(callId, callerDonorId, includePreScreening: true, ct);

        var now = DateTimeOffset.Now;
        bool flagged = PreScreeningForm.IsFlagged(answers);

        // Chi bao dieu phoi vien LAN DAU phieu chuyen sang "can luu y": nguoi
        // hien sua phieu nhieu lan khong duoc thanh nhieu thong bao.
        bool newlyFlagged = flagged && call.PreScreening is not { Flagged: true };

        if (call.PreScreening is null)
        {
            _db.PreScreenings.Add(new PreScreening
            {
                CallId = call.Id,
                FormVersion = PreScreeningForm.Version,
                AnswersJson = PreScreeningForm.ToJson(answers),
                Flagged = flagged,
                ConsentedAt = now,
                SubmittedAt = now
            });
        }
        else
        {
            // Moi lan gui lai la mot lan dong y moi voi noi dung moi.
            call.PreScreening.FormVersion = PreScreeningForm.Version;
            call.PreScreening.AnswersJson = PreScreeningForm.ToJson(answers);
            call.PreScreening.Flagged = flagged;
            call.PreScreening.ConsentedAt = now;
            call.PreScreening.SubmittedAt = now;
        }

        await SaveAsync(ct);

        if (newlyFlagged)
        {
            var r = call.CallRound.BloodRequest;
            await _notifier.NotifyDispatchersAsync(
                r,
                title: $"Người đang đến có thể không đạt khám – {FormatGroup(r)}",
                body: $"{MaskName(call.DonorId)} vừa khai phiếu có điểm cần lưu ý. "
                    + "Cân nhắc gọi thêm người dự phòng.",
                ct);
        }

        _logger.LogInformation(
            "Phieu khai truoc cho loi goi {CallId}: {State}", call.Id, flagged ? "can luu y" : "binh thuong");

        return new PreScreeningResultDto
        {
            Flagged = flagged,
            SubmittedAt = now,
            Message = flagged
                ? "Một vài câu trả lời cho thấy hôm nay bạn có thể không đạt khám. "
                  + "Nếu thấy không khỏe, hãy báo hủy để bệnh viện kịp gọi người khác. "
                  + "Nếu vẫn đến, nhân viên sẽ khám kỹ cho bạn."
                : "Đã gửi phiếu. Nhân viên sẽ xem trước khi bạn đến."
        };
    }

    /// <summary>
    /// Phieu da khai cua chinh nguoi hien (de mo lai sua). Null = chua khai.
    /// Chi chinh chu doc duoc: khong phai cua minh -> KeyNotFound (404),
    /// khong tiet lo loi goi do co ton tai hay khong.
    /// </summary>
    public async Task<MyPreScreeningDto?> GetMineAsync(
        Guid callId, Guid callerDonorId, CancellationToken ct = default)
    {
        var row = await _db.Calls
            .Where(c => c.Id == callId && c.DonorId == callerDonorId)
            .Select(c => new
            {
                Found = true,
                P = c.PreScreening == null
                    ? null
                    : new { c.PreScreening.FormVersion, c.PreScreening.AnswersJson, c.PreScreening.SubmittedAt }
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Khong tim thay loi goi nay.");

        if (row.P is null) return null;

        return new MyPreScreeningDto
        {
            FormVersion = row.P.FormVersion,
            Answers = PreScreeningForm.FromJson(row.P.AnswersJson),
            SubmittedAt = row.P.SubmittedAt
        };
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Nguoi hien bao "con khoang N phut nua toi". Bao lai thi ghi de.
    /// </summary>
    public async Task<EtaResultDto> SetEtaAsync(
        Guid callId, Guid callerDonorId, int minutes, CancellationToken ct = default)
    {
        if (minutes < MinEtaMinutes || minutes > MaxEtaMinutes)
            throw new ArgumentException(
                $"So phut phai tu {MinEtaMinutes} den {MaxEtaMinutes}.");

        var call = await LoadLiveCallAsync(callId, callerDonorId, includePreScreening: false, ct);
        var request = call.CallRound.BloodRequest;

        var now = DateTimeOffset.Now;
        var eta = now.AddMinutes(minutes);
        bool wasLate = call.EtaAt is { } old && old > request.Deadline;
        bool isLate = eta > request.Deadline;

        call.EtaAt = eta;
        await SaveAsync(ct);

        // Bao khi CHUYEN tu dung gio sang tre, khong bao lai moi lan bam.
        if (isLate && !wasLate)
        {
            int lateBy = (int)Math.Ceiling((eta - request.Deadline).TotalMinutes);
            await _notifier.NotifyDispatchersAsync(
                request,
                title: $"Người hiến báo đến sau hạn chót – {FormatGroup(request)}",
                body: $"{MaskName(call.DonorId)} báo còn khoảng {minutes} phút nữa mới tới, "
                    + $"trễ hạn chót khoảng {lateBy} phút. Cân nhắc gọi thêm người.",
                ct);
        }

        return new EtaResultDto { EtaAt = eta, AfterDeadline = isLate };
    }

    // =================================================================
    // Ho tro
    // =================================================================

    /// <summary>
    /// Loi goi cua chinh nguoi hien, dang "Da nhan loi" tren yeu cau con mo.
    /// Khong phai cua minh -> 404; da ket thuc -> 409.
    /// </summary>
    private async Task<Call> LoadLiveCallAsync(
        Guid callId, Guid callerDonorId, bool includePreScreening, CancellationToken ct)
    {
        IQueryable<Call> q = _db.Calls.Include(c => c.CallRound).ThenInclude(r => r.BloodRequest);
        if (includePreScreening) q = q.Include(c => c.PreScreening);

        var call = await q.FirstOrDefaultAsync(c => c.Id == callId && c.DonorId == callerDonorId, ct)
            ?? throw new KeyNotFoundException("Khong tim thay loi goi nay.");

        if (call.ResponseStatus != CallResponseStatus.Accepted
            || call.CallRound.BloodRequest.Status != RequestStatus.Open)
            throw new InvalidOperationException(
                "Loi goi nay khong con o trang thai dang den nen khong cap nhat duoc.");

        return call;
    }

    /// <summary>
    /// Luu, doi xung dot thanh 409 voi thong bao de hieu. Vi du nguoi hien
    /// bam "Khong den duoc" o may khac dung luc gui phieu: concurrency token
    /// tren Call.ResponseStatus lam lenh UPDATE that bai.
    /// </summary>
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (DbWriteConflicts.IsWriteConflict(e))
        {
            _db.ChangeTracker.Clear();
            throw new InvalidOperationException(
                "Loi goi vua duoc cap nhat o noi khac. Hay tai lai roi thu lai.");
        }
    }

    private static string MaskName(Guid donorId) => "ND-" + donorId.ToString()[..8].ToUpperInvariant();

    private static string FormatGroup(BloodRequest r)
        => r.BloodGroup + (r.RhFactor == RhFactor.Positive ? "+" : "-");
}
