using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;

namespace BloodDispatch.Tests.TestSupport;

/// <summary>
/// Thay cho Firebase trong kiem thu: chi ghi lai nhung gi le ra se gui,
/// de test kiem tra duoc "co bao dieu phoi vien khong, bao gi".
/// </summary>
internal sealed class RecordingNotifier : INotificationSender
{
    private readonly object _gate = new();
    private readonly List<DispatchService> _services = new();

    public List<(Guid RequestId, int CallCount)> CallBatches { get; } = new();
    public List<(Guid RequestId, string Title, string Body)> DispatcherMessages { get; } = new();
    public List<(Guid HospitalId, string Title, string Body, IReadOnlyDictionary<string, string> Data)> HospitalMessages { get; } = new();
    public List<(Guid DonorId, string Title, string Body, IReadOnlyDictionary<string, string> Data)> DonorMessages { get; } = new();

    /// <summary>true = gia lap Firebase loi: nem loi, khong ghi gi.</summary>
    public bool Fail { get; set; }

    /// <summary>Lan gui DAU TIEN cham di bay nhieu (gia lap Firebase cham).</summary>
    public TimeSpan FirstCallDelay { get; set; }

    private int _sends;

    private async Task BeforeSendAsync()
    {
        if (Interlocked.Increment(ref _sends) == 1 && FirstCallDelay > TimeSpan.Zero)
            await Task.Delay(FirstCallDelay);
        if (Fail) throw new InvalidOperationException("Firebase gia lap loi");
    }

    public async Task SendCallsAsync(BloodRequest request, IReadOnlyList<Call> calls, CancellationToken ct = default)
    {
        await BeforeSendAsync();
        lock (_gate) CallBatches.Add((request.Id, calls.Count));
    }

    public async Task NotifyDispatchersAsync(BloodRequest request, string title, string body, CancellationToken ct = default)
    {
        await BeforeSendAsync();
        lock (_gate) DispatcherMessages.Add((request.Id, title, body));
    }

    public async Task NotifyHospitalAsync(Guid hospitalId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        await BeforeSendAsync();
        lock (_gate) HospitalMessages.Add((hospitalId, title, body, data));
    }

    public async Task NotifyDonorAsync(Guid donorId, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
    {
        await BeforeSendAsync();
        lock (_gate) DonorMessages.Add((donorId, title, body, data));
    }

    /// <summary>DispatchService gui thong bao NEN - ghi nho de cho no gui xong.</summary>
    public void Track(DispatchService svc)
    {
        lock (_gate) _services.Add(svc);
    }

    /// <summary>
    /// Cho moi viec gui nen da xep hang xong. Goi TRUOC khi kiem tra
    /// CallBatches / DispatcherMessages, ke ca khi muon kiem tra "khong gui gi".
    /// </summary>
    public async Task SettleAsync()
    {
        DispatchService[] all;
        lock (_gate) all = _services.ToArray();
        foreach (var s in all) await s.BackgroundWork;
    }
}
