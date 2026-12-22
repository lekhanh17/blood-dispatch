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

    /// <summary>
    /// Bao cho dieu phoi vien cua benh vien so huu yeu cau (vd. nguoi hien
    /// vua tu huy). Chi gui toi tai khoan co HospitalId trung voi benh vien
    /// cua yeu cau: benh vien khac khong can, va khong duoc biet ca nay.
    /// </summary>
    Task NotifyDispatchersAsync(
        BloodRequest request, string title, string body, CancellationToken ct = default);

    /// <summary>
    /// Bao dieu phoi vien cua MOT benh vien, khong gan voi yeu cau mau nao
    /// (tinh nang C: nguoi hien vua dang ky / huy lich hien). [data] di kem
    /// de app mo dung man hinh khi bam vao.
    /// </summary>
    Task NotifyHospitalAsync(
        Guid hospitalId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default);

    /// <summary>Bao rieng mot nguoi hien (tinh nang C: benh vien nhan / tu choi lich).</summary>
    Task NotifyDonorAsync(
        Guid donorId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default);
}

/// <summary>Token thiet bi cua mot nguoi hien (theo ma Donors).</summary>
internal static class DonorDevices
{
    public static Task<List<string>> TokensAsync(AppDbContext db, Guid donorId, CancellationToken ct)
        => (from d in db.Donors
            where d.Id == donorId
            join dv in db.Devices on d.UserId equals dv.UserId
            select dv.FcmToken)
           .Distinct()
           .ToListAsync(ct);
}

/// <summary>
/// Tim token thiet bi cua dieu phoi vien thuoc mot benh vien. Dung chung
/// cho hai cai dat de cach chon nguoi nhan khong lech nhau.
/// </summary>
internal static class DispatcherDevices
{
    public static Task<List<string>> TokensForHospitalAsync(
        AppDbContext db, Guid hospitalId, CancellationToken ct)
        => (from dv in db.Devices
            join u in db.Users on dv.UserId equals u.Id
            where u.HospitalId == hospitalId
            select dv.FcmToken)
           .Distinct()
           .ToListAsync(ct);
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

    public async Task NotifyDispatchersAsync(
        BloodRequest request, string title, string body, CancellationToken ct = default)
    {
        var tokens = await DispatcherDevices.TokensForHospitalAsync(_db, request.HospitalId, ct);

        _logger.LogInformation(
            "Bao dieu phoi vien yeu cau {RequestId} ({TokenCount} thiet bi): {Title} - {Body}",
            request.Id, tokens.Count, title, body);
    }

    public async Task NotifyHospitalAsync(
        Guid hospitalId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        var tokens = await DispatcherDevices.TokensForHospitalAsync(_db, hospitalId, ct);
        _logger.LogInformation(
            "Bao dieu phoi vien benh vien {HospitalId} ({TokenCount} thiet bi): {Title} - {Body}",
            hospitalId, tokens.Count, title, body);
    }

    public async Task NotifyDonorAsync(
        Guid donorId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        var tokens = await DonorDevices.TokensAsync(_db, donorId, ct);
        _logger.LogInformation(
            "Bao nguoi hien {DonorId} ({TokenCount} thiet bi): {Title} - {Body}",
            donorId, tokens.Count, title, body);
    }
}