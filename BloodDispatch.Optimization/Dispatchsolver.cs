using System.Diagnostics;
using System.Globalization;
using Google.OrTools.Sat;

namespace BloodDispatch.Optimization;

// =====================================================================
// BỘ GIẢI BÀI TOÁN ĐIỀU PHỐI
//
// Phát biểu:
//   Biến quyết định : x_i thuộc {0,1} - có gọi ứng viên i hay không
//   Hàm mục tiêu    : minimize  SUM( c_i * x_i )
//   Ràng buộc C5    : SUM( x_i ) <= K
//   Ràng buộc C6    : SUM( p_i * x_i ) >= alpha * n
//
// Các ràng buộc cũng C1-C4 (tương thích nhóm máu, giãn cách hiến máu,
// khả năng đến kịp, tiêu chuẩn sức khỏe) được lọc trước khi dùng mô hình.
// Làm vậy vừa nhanh hơn, vừa cho phép ghi lại LÝ DO từng người bị loại -
// dữ liệu cần cho màn hình cảnh báo không khả thi.
//
// Lưu ý kỹ thuật: CP-SAT làm việc trên số nguyên, nên xác suất và chi phí
// được nhân 1000 rồi làm tròn trước khi đưa vào mô hình.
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
        // Bước 1: lọc ràng buộc cứng, ghi lại lý do loại từng người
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
        // Bước 2: kiểm tra khả thi trước khi gọi bộ giải
        // Nếu gọi hết mọi người đủ điều kiện mà vẫn không đủ kỳ vọng
        // thì bài toán vô nghiệm (không cần chạy CP-SAT).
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
        // Bước 3: dùng mô hình CP-SAT
        // -------------------------------------------------------------
        var model = new CpModel();
        int n = eligible.Count;

        var x = new BoolVar[n];
        var pScaled = new long[n];
        var cScaled = new long[n];

        for (int i = 0; i < n; i++)
        {
            x[i] = model.NewBoolVar($"call_{i}"); //biến nhị phân: có gọi người i hay ko
            pScaled[i] = (long)Math.Round(eligible[i].Probability * Scale);
            cScaled[i] = (long)Math.Round(eligible[i].Cost * Scale);
        }

        // C6 - dự kiến gom được máu
        model.Add(LinearExpr.WeightedSum(x, pScaled) >= (long)Math.Ceiling(required * Scale));

        // C5 - trần số lượt gọi một đợt
        model.Add(LinearExpr.Sum(x) <= opt.MaxCallsPerRound);

        // Hàm mục tiêu - tối thiểu hóa tổng chi phí gọi
        model.Minimize(LinearExpr.WeightedSum(x, cScaled));

        // -------------------------------------------------------------
        // Bước 4: giải
        // Giới hạn thời gian: trong cấp cứu, một nghiệm tốt ngay bây giờ
        // có giá trị hơn nghiệm tối ưu sau 3 phút.
        // CultureInfo.InvariantCulture là bắt buộc - trên máy đặt ngôn ngữ
        // tiếng Việt, số thập phân sẽ in ra dấu phẩy và làm hỏng tham số.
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
    // Ràng buộc cứng C1 - C4.
    // KHÔNG BAO GIỜ được nới lỏng các ràng buộc này ở bất kỳ bậc leo thang
    // nào. Đặc biệt là C2 (giãn cách hiến máu): đó là ràng buộc y tế bảo vệ
    // sức khỏe của chính người hiến.
    // -----------------------------------------------------------------
    private static ExclusionReason CheckHardConstraints(
        DonorCandidate d, BloodRequestInput r, SolverOptions o, DateTimeOffset now)
    {
        // C1 - tương thích nhóm máu
        if (o.SameBloodGroupOnly)
        {
            if (d.BloodGroup != r.BloodGroup || d.RhFactor != r.RhFactor)
                return ExclusionReason.BloodIncompatible;
        }
        else if (!BloodCompatibility.CanReceive(r.BloodGroup, r.RhFactor, d.BloodGroup, d.RhFactor))
        {
            return ExclusionReason.BloodIncompatible;
        }

        // C4 - tiêu chuẩn sức khỏe, độ tuổi, cân nặng
        if (!d.HealthEligible) return ExclusionReason.HealthNotEligible;
        if (d.Age < o.MinAge || d.Age > o.MaxAge) return ExclusionReason.AgeOutOfRange;
        if (d.WeightKg < o.MinWeightKg) return ExclusionReason.UnderWeight;

        // C2 - giãn cách hiến máu
        if (d.WeeksSinceLastDonation != int.MaxValue)
        {
            int daysSince = d.WeeksSinceLastDonation * 7;
            if (daysSince < o.MinGapDays) return ExclusionReason.DonationGapNotMet;
        }

        // C3 - khả năng đến kịp hạn chốt
        var arrival = now.AddMinutes(d.TravelTimeMinutes + o.PrepMinutes);
        if (arrival > r.Deadline) return ExclusionReason.CannotArriveInTime;

        // C5 - trần số lượt gọi một đợt
        if (d.RecentCallCount >= o.MaxCallsPer30Days) return ExclusionReason.CallLimitReached;

        return ExclusionReason.None;
    }

    public static string DescribeReason(ExclusionReason r) => r switch
    {
        ExclusionReason.BloodIncompatible => "Nhóm máu không tương thích",
        ExclusionReason.DonationGapNotMet => "Chưa đủ giãn cách hiến máu",
        ExclusionReason.CannotArriveInTime => "Không thể đến kịp hạn chốt",
        ExclusionReason.HealthNotEligible => "Không đạt tiêu chuẩn sức khỏe",
        ExclusionReason.AgeOutOfRange => "Ngoài độ tuổi cho phép",
        ExclusionReason.UnderWeight => "Không đủ cân nặng",
        ExclusionReason.CallLimitReached => "Đã đạt giới hạn số lượt gọi",
        _ => "Không rõ"
    };
}