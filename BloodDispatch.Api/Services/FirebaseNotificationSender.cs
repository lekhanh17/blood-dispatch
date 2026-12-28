using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using FirebaseAdmin.Messaging;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// GUI THONG BAO DAY THAT QUA FIREBASE CLOUD MESSAGING
//
// Moi loi goi -> mot thong bao rieng cho tung thiet bi cua nguoi hien do,
// vi moi thong bao mang ma loi goi (callId) khac nhau.
//
// Thiet ke:
//   - Thong bao co phan "notification" -> khi app tat hoac chay nen,
//     Android tu hien len khay thong bao, app khong can chay.
//   - Phan "data" mang callId, requestId -> bam vao thi app mo dung the.
//   - TimeToLive = thoi gian con lai cua loi goi: may dang tat mang luc
//     gui thi khi bat lai cung khong nhan thong bao da het han.
//   - Token bi Firebase bao khong con hop le (go app, xoa du lieu) thi
//     xoa khoi bang Devices de lan sau khong gui vo ich.
//
// That bai khi gui KHONG nem loi ra ngoai: DispatchService goi ham nay
// sau khi da ghi xong co so du lieu, thong bao loi khong duoc lam hong
// ket qua dieu phoi. Nguoi hien van thay loi goi nho co che tu tai lai.
// =====================================================================

public sealed class FirebaseNotificationSender : INotificationSender
{
    private readonly AppDbContext _db;
    private readonly ILogger<FirebaseNotificationSender> _logger;

    public FirebaseNotificationSender(AppDbContext db, ILogger<FirebaseNotificationSender> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task SendCallsAsync(
        BloodRequest request, IReadOnlyList<Call> calls, CancellationToken ct = default)
    {
        if (calls.Count == 0) return;

        var now = DateTimeOffset.Now;
        var donorIds = calls.Select(c => c.DonorId).ToList();

        // DonorId -> UserId -> cac token
        var donorUsers = await _db.Donors
            .Where(d => donorIds.Contains(d.Id))
            .Select(d => new { d.Id, d.UserId })
            .ToDictionaryAsync(x => x.Id, x => x.UserId, ct);

        var userIds = donorUsers.Values.Distinct().ToList();

        var tokensByUser = (await _db.Devices
                .Where(dv => userIds.Contains(dv.UserId))
                .Select(dv => new { dv.UserId, dv.FcmToken })
                .ToListAsync(ct))
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.FcmToken).ToList());

        string group = request.BloodGroup + (request.RhFactor == RhFactor.Positive ? "+" : "-");
        string priority = request.Priority switch
        {
            RequestPriority.Critical => "Khẩn cấp",
            RequestPriority.Urgent => "Gấp",
            _ => "Bình thường"
        };
        int unitsLeft = Math.Max(1, request.UnitsNeeded - request.UnitsFulfilled);
        string hospital = request.Hospital?.Name ?? "Bệnh viện";

        var messages = new List<Message>();

        foreach (var call in calls)
        {
            if (!donorUsers.TryGetValue(call.DonorId, out var userId)) continue;
            if (!tokensByUser.TryGetValue(userId, out var tokens)) continue;

            var ttl = call.ExpiresAt - now;
            if (ttl <= TimeSpan.Zero) continue;

            foreach (var token in tokens)
            {
                // Message.Token bi danh dau loi thoi (thu vien goi y dung Fid),
                // nhung app Flutter lay token bang FirebaseMessaging.getToken() -
                // day la registration token, phai gui qua truong Token. API
                // HTTP v1 cua FCM van ho tro day du truong nay.
#pragma warning disable CS0618
                messages.Add(new Message
                {
                    Token = token,
                    Notification = new Notification
                    {
                        Title = $"Cần máu {group} – {priority}",
                        Body = $"{hospital} cần {unitsLeft} đơn vị. "
                             + $"Bạn cách {call.DistanceMeters / 1000.0:0.0} km, "
                             + $"khoảng {call.TravelTimeMinutes} phút. Chạm để trả lời."
                    },
                    Data = new Dictionary<string, string>
                    {
                        ["type"] = "call",
                        ["callId"] = call.Id.ToString(),
                        ["requestId"] = request.Id.ToString()
                    },
                    Android = new AndroidConfig
                    {
                        // Uu tien cao: danh thuc may dang o che do tiet kiem pin
                        Priority = Priority.High,
                        TimeToLive = ttl
                    }
                });
#pragma warning restore CS0618
            }
        }

        if (messages.Count == 0)
        {
            _logger.LogInformation(
                "Yeu cau {RequestId}: {CallCount} loi goi nhung khong nguoi nao co thiet bi dang ky.",
                request.Id, calls.Count);
            return;
        }

        try
        {
            // SendEachAsync nhan toi da 500 thong bao mot lan
            var deadTokens = new List<string>();
            int success = 0;

            foreach (var batch in messages.Chunk(500))
            {
                var res = await FirebaseMessaging.DefaultInstance.SendEachAsync(batch, ct);
                success += res.SuccessCount;

                for (int i = 0; i < res.Responses.Count; i++)
                {
                    var r = res.Responses[i];
                    if (r.IsSuccess) continue;

                    var code = r.Exception?.MessagingErrorCode;
                    if (code is MessagingErrorCode.Unregistered
                             or MessagingErrorCode.InvalidArgument
                             or MessagingErrorCode.SenderIdMismatch)
#pragma warning disable CS0618
                        deadTokens.Add(batch[i].Token);
#pragma warning restore CS0618
                    else
                        _logger.LogWarning(r.Exception, "Gui FCM that bai");
                }
            }

            if (deadTokens.Count > 0)
                await _db.Devices
                    .Where(dv => deadTokens.Contains(dv.FcmToken))
                    .ExecuteDeleteAsync(ct);

            _logger.LogInformation(
                "Yeu cau {RequestId}: gui {Success}/{Total} thong bao, xoa {Dead} token het hieu luc.",
                request.Id, success, messages.Count, deadTokens.Count);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Mat mang, khoa Firebase sai... chi ghi log, khong lam hong dieu phoi
            _logger.LogError(e, "Khong gui duoc thong bao FCM cho yeu cau {RequestId}", request.Id);
        }
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Thong bao cho dieu phoi vien. Kieu "dispatcher" de ung dung biet day
    /// khong phai loi goi hien mau; requestId de bam vao la mo dung yeu cau.
    /// Loi khi gui chi ghi log, khong nem ra ngoai (giong SendCallsAsync).
    /// </summary>
    public async Task NotifyDispatchersAsync(
        BloodRequest request, string title, string body, CancellationToken ct = default)
    {
        try
        {
            var tokens = await DispatcherDevices.TokensForHospitalAsync(_db, request.HospitalId, ct);
            if (tokens.Count == 0) return;

#pragma warning disable CS0618
            var messages = tokens.Select(t => new Message
            {
                Token = t,
                Notification = new Notification { Title = title, Body = body },
                Data = new Dictionary<string, string>
                {
                    ["type"] = "dispatcher",
                    ["requestId"] = request.Id.ToString()
                },
                Android = new AndroidConfig
                {
                    Priority = Priority.High,
                    // Qua han chot thi thong bao khong con y nghia
                    TimeToLive = request.Deadline > DateTimeOffset.Now
                        ? request.Deadline - DateTimeOffset.Now
                        : TimeSpan.FromMinutes(5)
                }
            }).ToList();
#pragma warning restore CS0618

            var deadTokens = new List<string>();
            foreach (var batch in messages.Chunk(500))
            {
                var res = await FirebaseMessaging.DefaultInstance.SendEachAsync(batch, ct);
                for (int i = 0; i < res.Responses.Count; i++)
                {
                    var r = res.Responses[i];
                    if (r.IsSuccess) continue;

                    if (r.Exception?.MessagingErrorCode is MessagingErrorCode.Unregistered
                                                        or MessagingErrorCode.InvalidArgument
                                                        or MessagingErrorCode.SenderIdMismatch)
#pragma warning disable CS0618
                        deadTokens.Add(batch[i].Token);
#pragma warning restore CS0618
                    else
                        _logger.LogWarning(r.Exception, "Gui FCM cho dieu phoi vien that bai");
                }
            }

            if (deadTokens.Count > 0)
                await _db.Devices
                    .Where(dv => deadTokens.Contains(dv.FcmToken))
                    .ExecuteDeleteAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.LogError(e, "Khong gui duoc thong bao cho dieu phoi vien, yeu cau {RequestId}", request.Id);
        }
    }

    // -----------------------------------------------------------------
    // Tinh nang C: thong bao khong gan voi yeu cau mau (dang ky hien).
    // TTL 1 ngay: dang ky / lich hen van co y nghia trong ngay.
    // -----------------------------------------------------------------
    public async Task NotifyHospitalAsync(
        Guid hospitalId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        try
        {
            var tokens = await DispatcherDevices.TokensForHospitalAsync(_db, hospitalId, ct);
            await SendToTokensAsync(tokens, title, body, data, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.LogError(e, "Khong gui duoc thong bao cho benh vien {HospitalId}", hospitalId);
        }
    }

    public async Task NotifyDonorAsync(
        Guid donorId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        try
        {
            var tokens = await DonorDevices.TokensAsync(_db, donorId, ct);
            await SendToTokensAsync(tokens, title, body, data, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _logger.LogError(e, "Khong gui duoc thong bao cho nguoi hien {DonorId}", donorId);
        }
    }

    private async Task SendToTokensAsync(
        List<string> tokens, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct)
    {
        if (tokens.Count == 0) return;

#pragma warning disable CS0618
        var messages = tokens.Select(t => new Message
        {
            Token = t,
            Notification = new Notification { Title = title, Body = body },
            Data = new Dictionary<string, string>(data),
            Android = new AndroidConfig { Priority = Priority.High, TimeToLive = TimeSpan.FromDays(1) }
        }).ToList();
#pragma warning restore CS0618

        var deadTokens = new List<string>();
        foreach (var batch in messages.Chunk(500))
        {
            var res = await FirebaseMessaging.DefaultInstance.SendEachAsync(batch, ct);
            for (int i = 0; i < res.Responses.Count; i++)
            {
                var r = res.Responses[i];
                if (r.IsSuccess) continue;

                if (r.Exception?.MessagingErrorCode is MessagingErrorCode.Unregistered
                                                    or MessagingErrorCode.InvalidArgument
                                                    or MessagingErrorCode.SenderIdMismatch)
#pragma warning disable CS0618
                    deadTokens.Add(batch[i].Token);
#pragma warning restore CS0618
                else
                    _logger.LogWarning(r.Exception, "Gui FCM that bai");
            }
        }

        if (deadTokens.Count > 0)
            await _db.Devices
                .Where(dv => deadTokens.Contains(dv.FcmToken))
                .ExecuteDeleteAsync(ct);
    }
}
