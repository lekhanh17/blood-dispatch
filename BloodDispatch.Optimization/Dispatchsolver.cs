using System.Diagnostics;
using System.Globalization;
using Google.OrTools.Sat;

namespace BloodDispatch.Optimization;

// =====================================================================
// BO GIAI BAI TOAN DIEU PHOI
//
// Phat bieu:
//   Bien quyet dinh : x_i thuoc {0,1} - co goi ung vien i hay khong
//   Ham muc tieu    : minimize  SUM( c_i * x_i )
//   Rang buoc C5    : SUM( x_i ) <= K
//   Rang buoc C6    : SUM( p_i * x_i ) >= alpha * n
//
// Cac rang buoc cung C1-C4 (tuong thich nhom mau, gian cach hien mau,
// kha nang den kip, tieu chuan suc khoe) duoc loc TRUOC khi dung mo hinh.
// Lam vay vua nhanh hon, vua cho phep ghi lai LY DO tung nguoi bi loai -
// du lieu can cho man hinh canh bao khong kha thi.
//
// Luu y ky thuat: CP-SAT lam viec tren so nguyen, nen xac suat va chi phi
// duoc nhan 1000 roi lam tron truoc khi dua vao mo hinh.
// =====================================================================

public sealed class DispatchSolver
{
    private const int Scale = 1000;

    public DispatchResult Solve(
        BloodRequestInput request,
        IReadOnlyList<DonorCandidate> pool,
        SolverOptions opt,
        DateTimeOffset now)
    {
        var stopwatch = Stopwatch.StartNew();

        // -------------------------------------------------------------
        // Buoc 1: loc rang buoc cung, ghi lai ly do loai tung nguoi
        // -------------------------------------------------------------
        var breakdown = new Dictionary<ExclusionReason, int>();
        var eligible = new List<ScoredCandidate>();

        foreach (var donor in pool)
        {
            var reason = CheckHardConstraints(donor, request, opt, now);
            if (reason != ExclusionReason.None)
            {
                breakdown[reason] = breakdown.GetValueOrDefault(reason) + 1;
                continue;
            }

            eligible.Add(CandidateScorer.Score(donor, request, opt));
        }

        double required = opt.Alpha * request.UnitsNeeded;
        double maxAchievable = eligible.Sum(e => e.Probability);

        // -------------------------------------------------------------
        // Buoc 2: kiem tra kha thi truoc khi goi bo giai
        // Neu goi het moi nguoi du dieu kien ma van khong du ky vong
        // thi bai toan vo nghiem - khong can chay CP-SAT.
        // -------------------------------------------------------------
        if (eligible.Count == 0 || maxAchievable < required)
        {
            stopwatch.Stop();
            return new DispatchResult
            {
                IsFeasible = false,
                SolverStatus = eligible.Count == 0 ? "NO_ELIGIBLE_CANDIDATE" : "INSUFFICIENT_POOL",
                SolverDurationMs = (int)stopwatch.ElapsedMilliseconds,
                CandidatePoolSize = pool.Count,
                EligibleCount = eligible.Count,
                Selected = Array.Empty<ScoredCandidate>(),
                NotSelected = eligible,
                ExclusionBreakdown = breakdown,
                ExpectedUnits = maxAchievable,
                RequiredExpectedUnits = required
            };
        }

        // -------------------------------------------------------------
        // Buoc 3: dung mo hinh CP-SAT
        // -------------------------------------------------------------
        var model = new CpModel();
        int n = eligible.Count;

        var x = new BoolVar[n];
        var pScaled = new long[n];
        var cScaled = new long[n];

        for (int i = 0; i < n; i++)
        {
            x[i] = model.NewBoolVar($"call_{i}");
            pScaled[i] = (long)Math.Round(eligible[i].Probability * Scale);
            cScaled[i] = (long)Math.Round(eligible[i].Cost * Scale);
        }

        // C6 - du ky vong gom duoc mau
        model.Add(LinearExpr.WeightedSum(x, pScaled) >= (long)Math.Ceiling(required * Scale));

        // C5 - tran so loi goi mot dot
        model.Add(LinearExpr.Sum(x) <= opt.MaxCallsPerRound);

        // Ham muc tieu - toi thieu hoa tong chi phi goi
        model.Minimize(LinearExpr.WeightedSum(x, cScaled));

        // -------------------------------------------------------------
        // Buoc 4: giai
        // Gioi han thoi gian: trong cap cuu, mot nghiem tot ngay bay gio
        // co gia tri hon nghiem toi uu sau ba phut.
        // CultureInfo.InvariantCulture la bat buoc - tren may dat ngon ngu
        // tieng Viet, so thap phan se in ra dau phay va lam hong tham so.
        // -------------------------------------------------------------
        var solver = new CpSolver
        {
            StringParameters =
                $"max_time_in_seconds:{opt.TimeLimitSeconds.ToString(CultureInfo.InvariantCulture)}"
        };

        CpSolverStatus status = solver.Solve(model);
        stopwatch.Stop();

        bool solved = status is CpSolverStatus.Optimal or CpSolverStatus.Feasible;

        var selected = new List<ScoredCandidate>();
        var notSelected = new List<ScoredCandidate>();

        if (solved)
        {
            for (int i = 0; i < n; i++)
            {
                if (solver.Value(x[i]) == 1) selected.Add(eligible[i]);
                else notSelected.Add(eligible[i]);
            }
        }
        else
        {
            notSelected.AddRange(eligible);
        }

        return new DispatchResult
        {
            IsFeasible = solved,
            SolverStatus = status.ToString(),
            SolverDurationMs = (int)stopwatch.ElapsedMilliseconds,
            CandidatePoolSize = pool.Count,
            EligibleCount = eligible.Count,
            Selected = selected.OrderBy(s => s.Cost).ToList(),
            NotSelected = notSelected.OrderBy(s => s.Cost).ToList(),
            ExclusionBreakdown = breakdown,
            ExpectedUnits = selected.Sum(s => s.Probability),
            RequiredExpectedUnits = required
        };
    }

    // -----------------------------------------------------------------
    // Rang buoc cung C1 - C4.
    // KHONG BAO GIO duoc noi long cac rang buoc nay o bat ky bac leo thang
    // nao. Dac biet la C2 (gian cach hien mau): do la rang buoc y te bao ve
    // suc khoe cua chinh nguoi hien.
    // -----------------------------------------------------------------
    private static ExclusionReason CheckHardConstraints(
        DonorCandidate d, BloodRequestInput r, SolverOptions o, DateTimeOffset now)
    {
        // C1 - tuong thich nhom mau
        if (o.SameBloodGroupOnly)
        {
            if (d.BloodGroup != r.BloodGroup || d.RhFactor != r.RhFactor)
                return ExclusionReason.BloodIncompatible;
        }
        else if (!BloodCompatibility.CanReceive(r.BloodGroup, r.RhFactor, d.BloodGroup, d.RhFactor))
        {
            return ExclusionReason.BloodIncompatible;
        }

        // C4 - tieu chuan suc khoe, do tuoi, can nang
        if (!d.HealthEligible) return ExclusionReason.HealthNotEligible;
        if (d.Age < o.MinAge || d.Age > o.MaxAge) return ExclusionReason.AgeOutOfRange;
        if (d.WeightKg < o.MinWeightKg) return ExclusionReason.UnderWeight;

        // C2 - gian cach hien mau
        if (d.WeeksSinceLastDonation != int.MaxValue)
        {
            int daysSince = d.WeeksSinceLastDonation * 7;
            if (daysSince < o.MinGapDays) return ExclusionReason.DonationGapNotMet;
        }

        // C3 - kha nang den kip han chot
        var arrival = now.AddMinutes(d.TravelTimeMinutes + o.PrepMinutes);
        if (arrival > r.Deadline) return ExclusionReason.CannotArriveInTime;

        // Gioi han tan suat ca nhan
        if (d.RecentCallCount >= o.MaxCallsPer30Days) return ExclusionReason.CallLimitReached;

        return ExclusionReason.None;
    }

    public static string DescribeReason(ExclusionReason r) => r switch
    {
        ExclusionReason.BloodIncompatible => "Nhom mau khong tuong thich",
        ExclusionReason.DonationGapNotMet => "Chua du gian cach hien mau",
        ExclusionReason.CannotArriveInTime => "Khong the den kip han chot",
        ExclusionReason.HealthNotEligible => "Khong dat tieu chuan suc khoe",
        ExclusionReason.AgeOutOfRange => "Ngoai do tuoi cho phep",
        ExclusionReason.UnderWeight => "Khong du can nang",
        ExclusionReason.CallLimitReached => "Da dat gioi han so loi goi",
        _ => "Khong ro"
    };
}