using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;

namespace BloodDispatch.Tests.TestSupport;

/// <summary>
/// Thay cho Firebase trong kiem thu: chi ghi lai nhung gi le ra se gui,
/// de test kiem tra duoc "co bao dieu phoi vien khong, bao gi".
/// </summary>
internal sealed class RecordingNotifier : INotificationSender
{
    public List<(Guid RequestId, int CallCount)> CallBatches { get; } = new();
    public List<(Guid RequestId, string Title, string Body)> DispatcherMessages { get; } = new();

    public Task SendCallsAsync(BloodRequest request, IReadOnlyList<Call> calls, CancellationToken ct = default)
    {
        CallBatches.Add((request.Id, calls.Count));
        return Task.CompletedTask;
    }

    public Task NotifyDispatchersAsync(BloodRequest request, string title, string body, CancellationToken ct = default)
    {
        DispatcherMessages.Add((request.Id, title, body));
        return Task.CompletedTask;
    }
}
