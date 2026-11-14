using Microsoft.ML;

namespace BloodDispatch.Optimization;

// =====================================================================
// UOC LUONG XAC SUAT PHAN HOI (p_i trong rang buoc C6)
//
// Tach thanh giao dien de bo giai khong can biet xac suat den tu dau:
//   - HeuristicProbabilityEstimator : cong thuc tay, moc co so ban dau
//   - MlProbabilityEstimator        : mo hinh hoc may (FastTree) da huan
//                                     luyen tu du lieu mo phong
//
// Doi cach uoc luong khong phai sua mot dong nao trong mo hinh CP-SAT
// hay cac rang buoc C1-C6.
// =====================================================================

public interface IProbabilityEstimator
{
    /// <summary>Ten ngan, ghi vao log va ket qua mo phong.</summary>
    string Name { get; }

    double Estimate(DonorCandidate d, BloodRequestInput r, DateTimeOffset now, SolverOptions o);
}

/// <summary>Cong thuc tay - giu nguyen hanh vi cu cua he thong.</summary>
public sealed class HeuristicProbabilityEstimator : IProbabilityEstimator
{
    public static readonly HeuristicProbabilityEstimator Instance = new();

    public string Name => "Cong thuc tay";

    public double Estimate(DonorCandidate d, BloodRequestInput r, DateTimeOffset now, SolverOptions o)
        => CandidateScorer.EstimateProbability(d, o);
}

/// <summary>
/// Mo hinh hoc may doc tu file .zip do ResponseModelTrainer luu ra.
///
/// Dac trung tinh bang CHINH ham ResponseFeatures.Build() da dung luc
/// huan luyen, nen khong the lech nhau giua huan luyen va du doan.
/// </summary>
public sealed class MlProbabilityEstimator : IProbabilityEstimator, IDisposable
{
    /// <summary>Cot dau ra can doc cua mo hinh.</summary>
    public sealed class Output
    {
        public float Probability { get; set; }
    }

    /// <summary>
    /// Mo hinh duoc huan luyen tren nguoi hien DANG san sang (mo phong khong
    /// co trang thai tat). Nguoi da tat san sang thi giu he so giam cua cong
    /// thuc tay, de hanh vi o diem nay khong doi.
    /// </summary>
    private const double UnavailableFactor = 0.40;

    private readonly PredictionEngine<ResponseFeatures, Output> _engine;

    // PredictionEngine KHONG an toan khi nhieu luong dung chung. Trong API
    // bo giai la Singleton, hai yeu cau dieu phoi cung luc se goi song song,
    // nen phai khoa.
    private readonly object _lock = new();

    public string Name { get; }

    public MlProbabilityEstimator(string modelPath, string name = "Hoc may")
    {
        var ml = new MLContext(seed: 1);
        var model = ml.Model.Load(modelPath, out _);
        _engine = ml.Model.CreatePredictionEngine<ResponseFeatures, Output>(model);
        Name = name;
    }

    public double Estimate(DonorCandidate d, BloodRequestInput r, DateTimeOffset now, SolverOptions o)
    {
        var features = ResponseFeatures.Build(d, r, now);

        float p;
        lock (_lock) p = _engine.Predict(features).Probability;

        double prob = float.IsNaN(p) ? 0.01 : p;
        if (!d.IsAvailable) prob *= UnavailableFactor;

        return Math.Clamp(prob, 0.01, 0.97);
    }

    public void Dispose() => _engine.Dispose();
}