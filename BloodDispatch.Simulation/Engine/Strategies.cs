using BloodDispatch.Domain.Enums;
using BloodDispatch.Optimization;

namespace BloodDispatch.Simulation.Engine;

// =====================================================================
// BA CHIEN LUOC DEM SO SANH
//
//   B1 - Nhan tin hang loat : goi tat ca nguoi du dieu kien.
//                             Gan nhat voi cach lam thu cong hien nay.
//   B2 - Goi nguoi gan nhat : sap theo thoi gian di chuyen, lay mot so
//                             luong co dinh. Cach lam truc giac.
//   A  - Thuat toan de xuat : CP-SAT voi ham chi phi bon thanh phan.
//
// Ca ba nhan CUNG MOT tap ung vien da loc rang buoc cung, nen so sanh
// la cong bang: chi khac nhau o cach CHON trong tap do.
// =====================================================================

public interface IDispatchStrategy
{
    string Name { get; }

    IReadOnlyList<SimDonor> Select(
        IReadOnlyList<SimDonor> eligible,
        SimRequest request,
        int unitsRemaining,
        DateTimeOffset now,
        SimConfig cfg);
}


/// <summary>B1 - goi tat ca nguoi du dieu kien.</summary>
public sealed class MassTextStrategy : IDispatchStrategy
{
    public string Name => "B1-NhanTinHangLoat";

    public IReadOnlyList<SimDonor> Select(
        IReadOnlyList<SimDonor> eligible, SimRequest request,
        int unitsRemaining, DateTimeOffset now, SimConfig cfg)
        => eligible;
}


/// <summary>B2 - goi nguoi gan nhat, so luong bang ba lan so don vi can.</summary>
public sealed class NearestStrategy : IDispatchStrategy
{
    private const int Multiplier = 3;

    public string Name => "B2-GoiNguoiGanNhat";

    public IReadOnlyList<SimDonor> Select(
        IReadOnlyList<SimDonor> eligible, SimRequest request,
        int unitsRemaining, DateTimeOffset now, SimConfig cfg)
    {
        int take = Math.Max(1, unitsRemaining * Multiplier);

        return eligible
            .OrderBy(d => d.DistanceMeters[request.HospitalIndex])
            .Take(take)
            .ToList();
    }
}


/// <summary>A - thuat toan de xuat, dung bo giai CP-SAT.</summary>
public sealed class OptimizedStrategy : IDispatchStrategy
{
    private readonly DispatchSolver _solver = new();

    /// <summary>
    /// Tran so ung vien dua vao bo giai trong mot dot.
    /// Hai ly do:
    ///   1. Thuc te - dieu phoi vien khong bao gio can nhac 600 nguoi cung luc,
    ///      ban kinh tim kiem luon bi gioi han.
    ///   2. Thoi gian - so bien cua mo hinh CP-SAT bang so ung vien, cat bot
    ///      lam mo phong 12 thang chay duoc trong vai phut thay vi vai gio.
    /// Cat theo thoi gian di chuyen nen khong bo sot nguoi gan.
    /// Can ghi ro gioi han nay trong bao cao.
    /// </summary>
    private const int MaxPoolSize = 150;

    public string Name => "A-ThuatToanToiUu";

    public IReadOnlyList<SimDonor> Select(
        IReadOnlyList<SimDonor> eligible, SimRequest request,
        int unitsRemaining, DateTimeOffset now, SimConfig cfg)
    {
        if (eligible.Count == 0) return Array.Empty<SimDonor>();

        var shortlist = eligible.Count <= MaxPoolSize
            ? eligible
            : eligible
                .OrderBy(d => d.DistanceMeters[request.HospitalIndex])
                .Take(MaxPoolSize)
                .ToList();

        var today = DateOnly.FromDateTime(now.Date);
        var byId = new Dictionary<Guid, SimDonor>(shortlist.Count);
        var pool = new List<DonorCandidate>(shortlist.Count);

        foreach (var d in shortlist)
        {
            byId[d.Id] = d;
            pool.Add(new DonorCandidate
            {
                DonorId = d.Id,
                DisplayName = d.Id.ToString()[..8],
                BloodGroup = d.Group,
                RhFactor = d.Rh,
                DistanceMeters = d.DistanceMeters[request.HospitalIndex],
                TravelTimeMinutes = d.TravelMinutesTo(request.HospitalIndex, cfg.UrbanSpeedKmh),
                WeeksSinceLastDonation = d.WeeksSinceLastDonation(today),
                RecentCallCount = d.RecentCallCount(now),
                IsAvailable = d.Active,
                HealthEligible = d.HealthEligible,
                Age = d.Age,
                WeightKg = d.WeightKg
            });
        }

        var req = new BloodRequestInput
        {
            RequestId = Guid.NewGuid(),
            HospitalName = $"H{request.HospitalIndex}",
            BloodGroup = request.Group,
            RhFactor = request.Rh,
            UnitsNeeded = unitsRemaining,
            Deadline = request.Deadline,
            Priority = request.Priority
        };

        var opt = SolverOptions.ForPriority(request.Priority);
        var result = _solver.Solve(req, pool, opt, now);

        // Neu bo giai bao khong kha thi: khong the dat nguong ky vong C6 voi
        // tap ung vien hien co. Khi do goi theo kha nang tot nhat (nguoi gan
        // nhat truoc), nhung VAN GIU tran mot dot - neu goi het thi chien luoc A
        // se tu bien thanh B1 tren cac yeu cau kho, lam sai lech so lieu so sanh.
        if (!result.IsFeasible)
            return shortlist
                .OrderBy(d => d.DistanceMeters[request.HospitalIndex])
                .Take(opt.MaxCallsPerRound)
                .ToList();

        return result.Selected.Select(s => byId[s.Donor.DonorId]).ToList();
    }
}