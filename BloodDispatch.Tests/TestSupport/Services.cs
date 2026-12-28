using BloodDispatch.Api.Services;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BloodDispatch.Tests.TestSupport;

/// <summary>Dung DispatchService giong Program.cs nhung voi CSDL bo nho va thong bao gia.</summary>
internal static class Services
{
    public static DispatchService Dispatch(
        AppDbContext db, RecordingNotifier notifier, SolverTuning? tuning = null, ITravelTimeProvider? travel = null)
    {
        // Thong bao chay NEN trong scope rieng (giong Program.cs): scope do
        // phai mo CUNG CSDL bo nho va dung cung bo ghi thong bao gia.
        var options = (DbContextOptions<AppDbContext>)db.GetService<IDbContextOptions>();
        var provider = new ServiceCollection()
            .AddScoped(_ => new AppDbContext(options))
            .AddSingleton<INotificationSender>(notifier)
            .BuildServiceProvider();

        var svc = new DispatchService(db,
            new DispatchSolver(deterministic: true),
            tuning ?? SolverTuning.Default,
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DispatchService>.Instance,
            travel);
        notifier.Track(svc);
        return svc;
    }

    /// <summary>OfferService (tinh nang C) voi thong bao nen ghi vao [notifier].</summary>
    public static OfferService Offers(AppDbContext db, RecordingNotifier notifier)
    {
        var options = (DbContextOptions<AppDbContext>)db.GetService<IDbContextOptions>();
        var provider = new ServiceCollection()
            .AddScoped(_ => new AppDbContext(options))
            .AddSingleton<INotificationSender>(notifier)
            .BuildServiceProvider();

        return new OfferService(db, provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<OfferService>.Instance);
    }

    /// <summary>
    /// Ep bo giai goi nhung nguoi nay (neu qua rang buoc cung) - giong tinh
    /// nang PinnedDonorIds khi demo. Dung khi test can chac mot nguoi DUOC
    /// chon, vi trong CSDL bo nho moi nguoi gan nhu cung chi phi.
    /// </summary>
    public static SolverTuning Pin(params Guid[] donorIds)
        => SolverTuning.Default with { PinnedDonorIds = donorIds.ToHashSet() };
}
