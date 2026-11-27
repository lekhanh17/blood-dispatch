using BloodDispatch.Domain.Enums;
using BloodDispatch.Optimization;

namespace BloodDispatch.Simulation.Engine;

// =====================================================================
// CAC CHIEN LUOC DEM SO SANH
//
//   B1 - Nhan tin hang loat : goi tat ca nguoi du dieu kien.
//                             Gan nhat voi cach lam thu cong hien nay.
//   B2 - Goi nguoi gan nhat : sap theo thoi gian di chuyen, lay mot so
//                             luong co dinh. Cach lam truc giac.
//   A  - Thuat toan de xuat : CP-SAT voi ham chi phi bon thanh phan.
//                             Co the tao nhieu bien the A khac nhau o cach
//                             uoc luong xac suat (cong thuc tay / hoc may)
//                             va he so an toan alpha.
//
// Tat ca nhan CUNG MOT tap ung vien da loc rang buoc cung, nen so sanh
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


/// <summary>Cach goi khi bo giai bao khong kha thi.</summary>
public enum FallbackMode
{
    /// <summary>Cach cu: goi K nguoi gan nhat, bo qua ham chi phi.</summary>
    Nearest,

    /// <summary>
    /// Cach moi: noi rang buoc C6 xuong 90% ky vong lon nhat co the dat
    /// voi K loi goi, roi giai lai voi ham chi phi giu nguyen.
    /// Da thu nghiem va KHONG DUNG: dap ung giam, nhom O khong giam.
    /// </summary>
    Relaxed
}

/// <summary>A - thuat toan de xuat, dung bo giai CP-SAT.</summary>
public sealed class OptimizedStrategy : IDispatchStrategy
{
    private readonly DispatchSolver _solver;

    /// <summary>He so nhan alpha cua tung muc uu tien.</summary>
    public double AlphaScale { get; }

    /// <summary>Trong so phat do quy hiem L2. Null = giu mac dinh (2,0).</summary>
    public double? RarityWeight { get; }

    /// <summary>Dung xac suat tu mo hinh hoc may hay cong thuc tay.</summary>
    public bool UsesMachineLearning { get; }

    /// <summary>
    /// So dot goi bo giai bao KHONG KHA THI va phai goi theo khoang cach
    /// (bo qua do quy hiem). Cong don qua moi lan lap - de giai thich vi
    /// sao mot bien the dung nhieu mau nhom O.
    /// </summary>
    public int FallbackRounds { get; private set; }
    public int TotalRounds { get; private set; }

    /// <summary>Cach goi o cac dot khong kha thi.</summary>
    public FallbackMode Fallback { get; }

    /// <summary>
    /// So LOI GOI toi nguoi nhom O cho benh nhan khac nhom: tong cong va
    /// rieng o cac dot khong kha thi. Chien luoc khong biet ai se dong y nen
    /// dem loi goi, khong dem don vi mau. Dung de biet phan tieu hao nhom O
    /// den tu dot binh thuong hay tu dot goi du phong.
    /// </summary>
    public int FallbackONonOCalls { get; private set; }
    public int TotalONonOCalls { get; private set; }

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

    public string Name { get; }

    /// <param name="name">Ten bien the, in ra bang ket qua.</param>
    /// <param name="estimator">Null = cong thuc tay (A ban dau).</param>
    /// <param name="alphaScale">Nhan he so an toan alpha cua tung muc uu tien.</param>
    /// <param name="rarityWeight">Trong so phat do quy hiem L2. Null = mac dinh 2,0.</param>
    /// <param name="fallback">Cach goi khi bo giai bao khong kha thi.</param>
    /// <remarks>
    /// Bo giai luon chay che do TAT DINH trong mo phong: cung dau vao cho
    /// cung nghiem, de khac biet giua cac bien the A la do cach uoc luong
    /// xac suat, khong phai do nhieu cua CP-SAT da luong.
    /// </remarks>
    public OptimizedStrategy(
        string name = "A-ThuatToanToiUu",
        IProbabilityEstimator? estimator = null,
        double alphaScale = 1.0,
        double? rarityWeight = null,
        FallbackMode fallback = FallbackMode.Nearest)
    {
        Name = name;
        _solver = new DispatchSolver(estimator, deterministic: true);
        AlphaScale = alphaScale;
        RarityWeight = rarityWeight;
        UsesMachineLearning = estimator is not null;
        Fallback = fallback;
    }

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
                WeightKg = d.WeightKg,
                Gender = d.Gender,

                // Lich su quan sat duoc - dau vao cua mo hinh hoc may.
                // Dung y nhu CallRecord.Capture luc xuat du lieu huan luyen.
                History = new DonorHistory
                {
                    PrevCalls = d.CallsReceived,
                    PrevAccepts = d.Accepts,
                    PrevDeclines = d.Declines,
                    PrevIgnores = d.Ignores,
                    LastOutcome = d.LastOutcome,
                    DaysSinceLastCall = d.LastCallAt is { } lc ? (now - lc).TotalDays : null,
                    DaysSinceLastAccept = d.LastAcceptAt is { } la ? (now - la).TotalDays : null
                }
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
        if (AlphaScale != 1.0) opt = opt.WithAlpha(opt.Alpha * AlphaScale);
        if (RarityWeight is { } l2) opt = opt.WithRarity(l2);

        var result = Fallback == FallbackMode.Relaxed
            ? _solver.SolveBestEffort(req, pool, opt, now)
            : _solver.Solve(req, pool, opt, now);

        TotalRounds++;
        if (!result.IsFeasible) FallbackRounds++;

        List<SimDonor> chosen;

        if (result.IsFeasible || result.IsRelaxed)
        {
            chosen = result.Selected.Select(s => byId[s.Donor.DonorId]).ToList();
        }
        else if (Fallback == FallbackMode.Relaxed)
        {
            // Bo giai khong con ai du dieu kien (C1-C4 cua bo giai chat hon
            // bo loc cua mo phong, vd. tuoi/can nang). Khong goi ai.
            chosen = new List<SimDonor>();
        }
        else
        {
            // CACH CU: khong kha thi thi goi theo kha nang tot nhat (nguoi gan
            // nhat truoc), nhung VAN GIU tran mot dot - neu goi het thi chien
            // luoc A se tu bien thanh B1 tren cac yeu cau kho, lam sai lech so
            // lieu so sanh.
            chosen = shortlist
                .OrderBy(d => d.DistanceMeters[request.HospitalIndex])
                .Take(opt.MaxCallsPerRound)
                .ToList();
        }

        // Dem nguoi nhom O duoc goi cho benh nhan khac nhom
        if (request.Group != BloodGroup.O)
        {
            int oCalls = chosen.Count(d => d.Group == BloodGroup.O);
            TotalONonOCalls += oCalls;
            if (!result.IsFeasible) FallbackONonOCalls += oCalls;
        }

        return chosen;
    }
}