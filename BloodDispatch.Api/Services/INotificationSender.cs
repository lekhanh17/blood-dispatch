using BloodDispatch.Domain.Entities;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// LOP GUI THONG BAO
//
// Tach thanh giao dien de chay duoc ngay ca khi chua cau hinh Firebase.
// Co hai cai dat:
//   - FirebaseNotificationSender : day thong bao that qua FCM
//   - ConsoleNotificationSender  : chi ghi log, dung khi chua co file khoa
//                                  Firebase (vd. may khac clone repo ve)
// Program.cs chon mot trong hai luc khoi dong. DispatchService chi biet
// INotificationSender, khong phai sua gi khi doi cach gui.
// =====================================================================

public interface INotificationSender
{
    Task SendCallsAsync(BloodRequest request, IReadOnlyList<Call> calls, CancellationToken ct = default);
}

/// <summary>
/// Ban du phong: ghi ra log thay vi day thong bao that.
/// Program.cs tu dung ban nay khi khong tim thay file khoa Firebase.
/// </summary>
public sealed class ConsoleNotificationSender : INotificationSender
{
    private readonly AppDbContext _db;
    private readonly ILogger<ConsoleNotificationSender> _logger;

    public ConsoleNotificationSender(AppDbContext db, ILogger<ConsoleNotificationSender> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task SendCallsAsync(
        BloodRequest request, IReadOnlyList<Call> calls, CancellationToken ct = default)
    {
        var donorIds = calls.Select(c => c.DonorId).ToList();

        var userIds = await _db.Donors
            .Where(d => donorIds.Contains(d.Id))
            .Select(d => new { d.Id, d.UserId })
            .ToDictionaryAsync(x => x.Id, x => x.UserId, ct);

        var tokens = await _db.Devices
            .Where(dv => userIds.Values.Contains(dv.UserId))
            .Select(dv => dv.FcmToken)
            .ToListAsync(ct);

        _logger.LogInformation(
            "Gui {CallCount} loi goi cho yeu cau {RequestId} tai {Hospital}. "
          + "Co {TokenCount} thiet bi dang ky nhan thong bao.",
            calls.Count, request.Id, request.Hospital?.Name ?? "?", tokens.Count);

        foreach (var call in calls)
            _logger.LogInformation(
                "  -> Nguoi hien {DonorId}: xac suat du doan {Probability:P0}, "
              + "cach {Km:F1} km, het han luc {ExpiresAt:HH:mm}",
                call.DonorId, call.PredictedProbability,
                call.DistanceMeters / 1000.0, call.ExpiresAt);
    }
}