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
// Xác suất p_i lấy từ IProbabilityEstimator: công thức tay (mặc định)
// hoặc mô hình học máy. Mô hình CP-SAT không thay đổi.
//
// Lưu ý kỹ thuật: CP-SAT làm việc trên số nguyên, nên xác suất và chi phí
// được nhân 1000 rồi làm tròn trước khi đưa vào mô hình.
// =====================================================================

public sealed class DispatchSolver
{
    private const int Scale = 1000;

    private readonly IProbabilityEstimator _estimator;
    private readonly bool _deterministic;

    /// <param name="estimator">Null = dùng công thức tay như trước.</param>
    /// <param name="deterministic">
    /// true = một luồng, hạt ngẫu nhiên cố định, giới hạn thời gian TẤT ĐỊNH.
    /// Cùng đầu vào luôn cho cùng kết quả - bắt buộc khi so sánh các cấu
    /// hình trong mô phỏng. Mặc định false: API cần nhanh hơn cần lặp lại.
    /// </param>
    public DispatchSolver(IProbabilityEstimator? estimator = null, bool deterministic = false)
    {
        _estimator = estimator ?? HeuristicProbabilityEstimator.Instance;
        _deterministic = deterministic;
    }

    /// <summary>Tên cách ước lượng xác suất đang dùng.</summary>
    public string EstimatorName => _estimator.Name;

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

            double p = _estimator.Estimate(donor, request, now, opt);
            eligible.Add(CandidateScorer.Score(donor, request, opt, p));
        }

        double required = opt.Alpha * request.UnitsNeeded;
        double maxAchievable = eligible.Sum(e => e.ExpectedYield);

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
            x[i] = model.NewBoolVar($"call_{i}"); //có gọi người i hay ko
            pScaled[i] = (long)Math.Round(eligible[i].ExpectedYield * Scale);
            cScaled[i] = (long)Math.Round(eligible[i].Cost * Scale);
        }

        // C6 - dự kiến gom được máu
        model.Add(LinearExpr.WeightedSum(x, pScaled) >= (long)Math.Ceiling(required * Scale));

        // C5 - trần số lượt gọi một đợt
        model.Add(LinearExpr.Sum(x) <= opt.MaxCallsPerRound);

        // Người hiến được chỉ định: cố định x_i = 1 (bắt buộc gọi).
        // Chỉ áp cho người ĐÃ qua ràng buộc cứng (nằm trong eligible),
        // nên chỉ định không bao giờ vượt qua ràng buộc y tế.
        if (opt.PinnedDonorIds.Count > 0)
        {
            for (int i = 0; i < n; i++)
            {
                if (opt.PinnedDonorIds.Contains(eligible[i].Donor.DonorId))
                    model.Add(LinearExpr.Sum(new[] { x[i] }) == 1);
            }
        }

        // Hàm mục tiêu - tối thiểu hóa tổng chi phí gọi
        model.Minimize(LinearExpr.WeightedSum(x, cScaled));

        // -------------------------------------------------------------
        // Bước 4: giải
        // Giới hạn thời gian: trong cấp cứu, một nghiệm tốt ngay bây giờ
        // có giá trị hơn nghiệm tối ưu sau 3 phút.
        // CultureInfo.InvariantCulture là bắt buộc - trên máy đặt ngôn ngữ
        // tiếng Việt, số thập phân sẽ in ra dấu phẩy và làm hỏng tham số.
        //
        // Chế độ tất định: CP-SAT mặc định chạy nhiều luồng song song và
        // dừng theo đồng hồ thật, nên hai lần chạy có thể ra hai nghiệm khác
        // nhau. Một luồng + hạt cố định + max_deterministic_time (đo bằng
        // khối lượng tính toán, không phụ thuộc máy nhanh hay chậm) thì
        // cùng đầu vào luôn cho cùng nghiệm.
        // -------------------------------------------------------------
        string limit = opt.TimeLimitSeconds.ToString(CultureInfo.InvariantCulture);
        string parameters = _deterministic
            ? $"num_workers:1 random_seed:42 max_deterministic_time:{limit} max_time_in_seconds:60"
            : $"max_time_in_seconds:{limit}";

        var solver = new CpSolver { StringParameters = parameters };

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
            ExpectedUnits = selected.Sum(s => s.ExpectedYield),
            RequiredExpectedUnits = required
        };
    }

    // -----------------------------------------------------------------
    // GIẢI "CỐ GẮNG TỐI ĐA" KHI BÀI TOÁN GỐC KHÔNG KHẢ THI
    //
    // Không khả thi nghĩa là không có tập <= K người nào đạt được kỳ vọng
    // alpha * n. Lúc đó vẫn phải gọi ai đó - câu hỏi là gọi AI.
    //
    // Cách cũ (trong mô phỏng): gọi K người GẦN NHẤT. Cách này bỏ qua toàn
    // bộ hàm chi phí, nên đúng ở những đợt khó nhất hệ thống lại tiêu nhóm O
    // và gọi dồn người đã mệt như chiến lược B2.
    //
    // Cách mới: NỚI ràng buộc C6 rồi giải lại, hàm mục tiêu giữ nguyên.
    //   best   = tổng xác suất của K người có xác suất cao nhất
    //            (kỳ vọng lớn nhất có thể đạt với trần K lời gọi)
    //   target = relaxation * best          (mặc định 0,9)
    //   Giải lại với C6: SUM(p_i * x_i) >= target
    //
    // Ý nghĩa: chấp nhận kỳ vọng thấp hơn tối đa 10% so với mức tốt nhất
    // có thể, để đổi lấy việc chọn người theo chi phí (độ quý hiếm, mức
    // mệt mỏi, khoảng cách) thay vì chỉ theo xác suất.
    //
    // Trường hợp số người đủ điều kiện <= K: gọi hết - không còn gì để chọn.
    // Kết quả trả về có IsFeasible = false và IsRelaxed = true để nơi gọi
    // vẫn biết đây là đợt không đạt ngưỡng an toàn.
    //
    // KẾT QUẢ THỬ NGHIỆM (mô phỏng 12 tháng, 10 hạt): KHÔNG DÙNG.
    //   - Đáp ứng giảm ~1 điểm (công thức tay, p = 0,005).
    //   - Nhóm O không giảm: người nhóm O được gọi ở đợt không khả thi
    //     (yêu cầu khó, ở xa, ban đêm) hầu như không nhận lời.
    //   - Số đợt không khả thi tăng gần gấp đôi do hiệu ứng dây chuyền:
    //     thu ít hơn -> đợt sau thiếu nhiều hơn -> lại không khả thi.
    // Giữ lại mã để tái lập thí nghiệm trong báo cáo.
    // -----------------------------------------------------------------
    public DispatchResult SolveBestEffort(
        BloodRequestInput request,
        IReadOnlyList<DonorCandidate> pool,
        SolverOptions opt,
        DateTimeOffset now,
        double relaxation = 0.9)
    {
        var first = Solve(request, pool, opt, now);
        if (first.IsFeasible || first.EligibleCount == 0) return first;

        // Khi không khả thi, NotSelected chứa toàn bộ người đủ điều kiện
        var eligible = first.NotSelected;
        int k = opt.MaxCallsPerRound;

        if (eligible.Count <= k)
            return Relaxed(first, eligible, "RELAXED_CALL_ALL", first.SolverDurationMs);

        double best = eligible
            .OrderByDescending(e => e.ExpectedYield)
            .Take(k)
            .Sum(e => e.ExpectedYield);

        double target = relaxation * best;
        var relaxedOpt = opt.WithAlpha(target / Math.Max(request.UnitsNeeded, 1));
        var second = Solve(request, pool, relaxedOpt, now);
        int duration = first.SolverDurationMs + second.SolverDurationMs;

        if (second.IsFeasible)
            return Relaxed(first, second.Selected, "RELAXED_" + second.SolverStatus, duration);

        // Hầu như không xảy ra (target < best nên luôn có nghiệm). Phòng hờ:
        // lấy K người có xác suất cao nhất.
        var topK = eligible.OrderByDescending(e => e.ExpectedYield).Take(k).ToList();
        return Relaxed(first, topK, "RELAXED_TOP_PROBABILITY", duration);
    }

    private static DispatchResult Relaxed(
        DispatchResult original,
        IReadOnlyList<ScoredCandidate> selected,
        string status,
        int durationMs)
    {
        var chosen = selected.Select(s => s.Donor.DonorId).ToHashSet();

        return new DispatchResult
        {
            IsFeasible = false,
            IsRelaxed = true,
            SolverStatus = status,
            SolverDurationMs = durationMs,
            CandidatePoolSize = original.CandidatePoolSize,
            EligibleCount = original.EligibleCount,
            Selected = selected.OrderBy(s => s.Cost).ToList(),
            NotSelected = original.NotSelected
                .Where(s => !chosen.Contains(s.Donor.DonorId))
                .OrderBy(s => s.Cost)
                .ToList(),
            ExclusionBreakdown = original.ExclusionBreakdown,
            ExpectedUnits = selected.Sum(s => s.ExpectedYield),
            RequiredExpectedUnits = original.RequiredExpectedUnits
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
        else if (!BloodComponents.CanReceive(r.Component, r.BloodGroup, r.RhFactor, d.BloodGroup, d.RhFactor))
        {
            // Muc 6.4: quy tac tuong thich tuy che pham (huyet tuong nguoc
            // voi hong cau). Mau toan phan van dung bang hong cau nhu cu.
            return ExclusionReason.BloodIncompatible;
        }

        // C4 - tiêu chuẩn sức khỏe, độ tuổi, cân nặng
        if (!d.HealthEligible) return ExclusionReason.HealthNotEligible;
        if (d.Age < o.MinAge || d.Age > o.MaxAge) return ExclusionReason.AgeOutOfRange;
        if (d.WeightKg < o.MinWeightFor(d.Gender)) return ExclusionReason.UnderWeight;

        // C2 - giãn cách hiến máu
        if (d.WeeksSinceLastDonation != int.MaxValue)
        {
            // Muc 6.4: gian cach theo loai da hien lan gan nhat (TT26 Dieu 6).
            int daysSince = d.WeeksSinceLastDonation * 7;
            if (daysSince < BloodComponents.MinGapDays(d.LastDonationComponent, o))
                return ExclusionReason.DonationGapNotMet;
        }

        // C3 - khả năng đến kịp hạn chốt
        var arrival = now.AddMinutes(d.TravelTimeMinutes + o.PrepMinutes);
        if (arrival > r.Deadline) return ExclusionReason.CannotArriveInTime;

        // C5a - trần số lời gọi mỗi người trong 30 ngày (có thể tắt trong cấu hình)
        if (o.EnforceCallLimit && d.RecentCallCount >= o.MaxCallsPer30Days)
            return ExclusionReason.CallLimitReached;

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