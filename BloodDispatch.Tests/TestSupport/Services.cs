using BloodDispatch.Api.Services;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.Extensions.Logging.Abstractions;

namespace BloodDispatch.Tests.TestSupport;

/// <summary>Dung DispatchService giong Program.cs nhung voi CSDL bo nho va thong bao gia.</summary>
internal static class Services
{
    public static DispatchService Dispatch(AppDbContext db, RecordingNotifier notifier)
        => new(db,
               new DispatchSolver(deterministic: true),
               SolverTuning.Default,
               notifier,
               NullLogger<DispatchService>.Instance);
}
