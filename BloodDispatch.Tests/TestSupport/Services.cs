using BloodDispatch.Api.Services;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.Extensions.Logging.Abstractions;

namespace BloodDispatch.Tests.TestSupport;

/// <summary>Dung DispatchService giong Program.cs nhung voi CSDL bo nho va thong bao gia.</summary>
internal static class Services
{
    public static DispatchService Dispatch(
        AppDbContext db, RecordingNotifier notifier, SolverTuning? tuning = null, ITravelTimeProvider? travel = null)
        => new(db,
               new DispatchSolver(deterministic: true),
               tuning ?? SolverTuning.Default,
               notifier,
               NullLogger<DispatchService>.Instance,
               travel);

    /// <summary>
    /// Ep bo giai goi nhung nguoi nay (neu qua rang buoc cung) - giong tinh
    /// nang PinnedDonorIds khi demo. Dung khi test can chac mot nguoi DUOC
    /// chon, vi trong CSDL bo nho moi nguoi gan nhu cung chi phi.
    /// </summary>
    public static SolverTuning Pin(params Guid[] donorIds)
        => SolverTuning.Default with { PinnedDonorIds = donorIds.ToHashSet() };
}
