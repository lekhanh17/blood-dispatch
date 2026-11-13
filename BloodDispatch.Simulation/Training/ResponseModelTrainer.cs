using System.Globalization;
using System.Text;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Optimization;
using Microsoft.ML;

namespace BloodDispatch.Simulation.Training;

// =====================================================================
// HUAN LUYEN VA DANH GIA MO HINH DU DOAN XAC SUAT PHAN HOI
//
// Dau vao : du-lieu-huan-luyen/calls.csv (bo mo phong xuat ra)
// Dau ra  : mo-hinh/response-model.zip       (mo hinh tot nhat)
//           mo-hinh/danh-gia.csv              (bang so lieu)
//           mo-hinh/hieu-chinh.csv            (du lieu ve bieu do hieu chinh)
//
// So sanh BON cach uoc luong tren CUNG tap kiem tra:
//   1. Cong thuc tay  - CandidateScorer.EstimateProbability (moc co so)
//   2. Hoi quy logistic - mo hinh tuyen tinh, de giai thich
//   3. FastTree       - gradient boosting, bat duoc tuong tac phi tuyen
//   4. "Toan tri"     - xac suat THAT cua the gioi mo phong. Khong mo hinh
//                       nao vuot duoc moc nay; no cho biet con cach bao xa.
//
// Tach tap theo LAN LAP (hat ngau nhien), khong tron ngau nhien tung dong:
// 7 lan lap dau de huan luyen, 3 lan sau de kiem tra. Moi lan lap co dong
// yeu cau mau rieng, nen tap kiem tra la nhung tinh huong mo hinh chua
// tung thay.
// =====================================================================

public static class ResponseModelTrainer
{
    private const string OptimizedStrategyName = "A-ThuatToanToiUu";

    /// <summary>Mot dong da doc tu CSV, kem moi thu can de danh gia.</summary>
    private sealed record Sample(
        int Seed, string Strategy, bool Label,
        double TrueProbability, double HeuristicProbability,
        int TravelMinutes, int Hour, ResponseFeatures Features);

    /// <summary>Cot dau ra cua ML.NET can doc lai.</summary>
    public sealed class ProbabilityRow
    {
        public float Probability { get; set; }
    }

    private sealed record Metrics(
        int Count, double Auc, double LogLoss, double Brier,
        double MeanPredicted, double ObservedRate, double Ece);

    // -----------------------------------------------------------------
    public static void Run(string csvPath, string outputDir)
    {
        if (!File.Exists(csvPath))
        {
            Console.WriteLine($"Khong tim thay {csvPath}");
            Console.WriteLine("Hay chay mo phong truoc (ExportTrainingData = true).");
            return;
        }

        Directory.CreateDirectory(outputDir);

        // -------------------------------------------------------------
        // 1. Doc du lieu
        // -------------------------------------------------------------
        Console.WriteLine($"Doc {csvPath} ...");
        var samples = LoadSamples(csvPath);

        var seeds = samples.Select(s => s.Seed).Distinct().OrderBy(s => s).ToList();
        int trainSeedCount = Math.Max(1, (int)Math.Round(seeds.Count * 0.7));
        var trainSeeds = seeds.Take(trainSeedCount).ToHashSet();

        var train = samples.Where(s => trainSeeds.Contains(s.Seed)).ToList();
        var test = samples.Where(s => !trainSeeds.Contains(s.Seed)).ToList();

        Console.WriteLine($"  Tong     : {samples.Count:N0} loi goi, ti le dong y {samples.Average(s => s.Label ? 1.0 : 0.0):P1}");
        Console.WriteLine($"  Huan luyen: {train.Count:N0} dong ({trainSeeds.Count} lan lap)");
        Console.WriteLine($"  Kiem tra : {test.Count:N0} dong ({seeds.Count - trainSeeds.Count} lan lap)");
        Console.WriteLine();

        // -------------------------------------------------------------
        // 2. Huan luyen hai mo hinh
        // -------------------------------------------------------------
        var ml = new MLContext(seed: 42);
        var trainView = ml.Data.LoadFromEnumerable(train.Select(s => s.Features));
        var testView = ml.Data.LoadFromEnumerable(test.Select(s => s.Features));

        Console.WriteLine("Huan luyen hoi quy logistic ...");
        var lrPipeline = ml.Transforms.Concatenate("Features", ResponseFeatures.FeatureNames)
            .Append(ml.Transforms.NormalizeMeanVariance("Features"))
            .Append(ml.BinaryClassification.Trainers.LbfgsLogisticRegression());
        var lrModel = lrPipeline.Fit(trainView);

        Console.WriteLine("Huan luyen FastTree (gradient boosting) ...");
        var ftPipeline = ml.Transforms.Concatenate("Features", ResponseFeatures.FeatureNames)
            .Append(ml.BinaryClassification.Trainers.FastTree(
                numberOfLeaves: 31,
                numberOfTrees: 300,
                minimumExampleCountPerLeaf: 100,
                learningRate: 0.05));
        var ftModel = ftPipeline.Fit(trainView);
        Console.WriteLine();

        double[] lrPred = Predict(ml, lrModel, testView);
        double[] ftPred = Predict(ml, ftModel, testView);

        var models = new (string Name, double[] Pred)[]
        {
            ("Cong thuc tay", test.Select(s => s.HeuristicProbability).ToArray()),
            ("Hoi quy logistic", lrPred),
            ("FastTree", ftPred),
            ("Toan tri (moc tran)", test.Select(s => s.TrueProbability).ToArray())
        };

        // -------------------------------------------------------------
        // 3. Danh gia tren nhieu tap con
        // -------------------------------------------------------------
        var subsets = new (string Name, Func<Sample, bool> Filter)[]
        {
            ("Tat ca", _ => true),
            ("Chien luoc A", s => s.Strategy == OptimizedStrategyName),
            ("Ban dem (ngoai 7h-20h)", s => s.Hour is < 7 or > 20),
            ("Xa hon 35 phut", s => s.TravelMinutes > 35)
        };

        var evalRows = new List<string>
        {
            "TapCon,MoHinh,SoDong,AUC,LogLoss,Brier,XacSuatDuDoanTB,TiLeThucTe,TiSoDuDoanTrenThucTe,ECE"
        };

        foreach (var (subsetName, filter) in subsets)
        {
            var idx = Enumerable.Range(0, test.Count).Where(i => filter(test[i])).ToArray();
            if (idx.Length == 0) continue;

            var y = idx.Select(i => test[i].Label).ToArray();

            Console.WriteLine($"=== {subsetName} ({idx.Length:N0} dong, ti le dong y thuc te {y.Average(v => v ? 1.0 : 0.0):P1}) ===");
            Console.WriteLine($"{"Mo hinh",-22}{"AUC",8}{"LogLoss",10}{"Brier",9}{"Du doan/Thuc te",18}{"ECE",8}");

            foreach (var (name, pred) in models)
            {
                var p = idx.Select(i => pred[i]).ToArray();
                var m = Evaluate(p, y);
                double ratio = m.ObservedRate == 0 ? 0 : m.MeanPredicted / m.ObservedRate;

                Console.WriteLine(
                    $"{name,-22}{m.Auc,8:F3}{m.LogLoss,10:F4}{m.Brier,9:F4}{ratio,18:F2}{m.Ece,8:F3}");

                evalRows.Add(string.Join(',',
                    subsetName, name, m.Count,
                    F(m.Auc), F(m.LogLoss), F(m.Brier),
                    F(m.MeanPredicted), F(m.ObservedRate), F(ratio), F(m.Ece)));
            }
            Console.WriteLine();
        }

        // -------------------------------------------------------------
        // 4. Du lieu bieu do hieu chinh (tap kiem tra day du)
        // -------------------------------------------------------------
        var calibRows = new List<string> { "MoHinh,Khoang,XacSuatDuDoanTB,TiLeThucTe,SoDong" };
        var yAll = test.Select(s => s.Label).ToArray();

        foreach (var (name, pred) in models)
            foreach (var (bin, meanP, rate, count) in CalibrationBins(pred, yAll, 10))
                calibRows.Add(string.Join(',', name, bin, F(meanP), F(rate), count));

        // -------------------------------------------------------------
        // 5. He so hoi quy logistic - doc duoc mo hinh "nghi" gi
        // (dac trung da chuan hoa nen do lon he so so sanh duoc voi nhau)
        // -------------------------------------------------------------
        var weights = lrModel.LastTransformer.Model.SubModel.Weights;
        Console.WriteLine("He so hoi quy logistic (da chuan hoa, xep theo do lon):");
        foreach (var (name, w) in ResponseFeatures.FeatureNames
                     .Zip(weights, (n, w) => (n, w))
                     .OrderByDescending(t => Math.Abs(t.w)))
            Console.WriteLine($"  {name,-22}{w,9:+0.000;-0.000}");
        Console.WriteLine();

        // -------------------------------------------------------------
        // 6. Luu mo hinh
        // Chon mo hinh co LogLoss thap nhat tren tap kiem tra. LogLoss phat
        // nang xac suat sai lech - dung thu rang buoc C6 can, vi C6 cong
        // truc tiep cac xac suat lai voi nhau.
        // -------------------------------------------------------------
        var lrLoss = Evaluate(lrPred, yAll).LogLoss;
        var ftLoss = Evaluate(ftPred, yAll).LogLoss;

        ml.Model.Save(lrModel, trainView.Schema, Path.Combine(outputDir, "response-model-logistic.zip"));
        ml.Model.Save(ftModel, trainView.Schema, Path.Combine(outputDir, "response-model-fasttree.zip"));

        bool ftBetter = ftLoss <= lrLoss;
        var bestPath = Path.Combine(outputDir, "response-model.zip");
        if (ftBetter) ml.Model.Save(ftModel, trainView.Schema, bestPath);
        else ml.Model.Save(lrModel, trainView.Schema, bestPath);

        File.WriteAllLines(Path.Combine(outputDir, "danh-gia.csv"), evalRows, Encoding.UTF8);
        File.WriteAllLines(Path.Combine(outputDir, "hieu-chinh.csv"), calibRows, Encoding.UTF8);

        Console.WriteLine($"Mo hinh duoc chon: {(ftBetter ? "FastTree" : "Hoi quy logistic")} (LogLoss thap nhat)");
        Console.WriteLine($"Da luu: {bestPath}");
        Console.WriteLine($"Da xuat: {Path.Combine(outputDir, "danh-gia.csv")}");
        Console.WriteLine($"Da xuat: {Path.Combine(outputDir, "hieu-chinh.csv")}");
    }

    // =================================================================
    // Doc CSV
    // =================================================================
    private static List<Sample> LoadSamples(string path)
    {
        var inv = CultureInfo.InvariantCulture;
        var scoringOptions = new SolverOptions();
        var list = new List<Sample>();

        using var reader = new StreamReader(path, Encoding.UTF8);
        var header = reader.ReadLine()!.Split(',');
        var col = header.Select((name, i) => (name, i)).ToDictionary(t => t.name, t => t.i);

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var f = line.Split(',');

            string S(string name) => f[col[name]];
            int I(string name) => int.Parse(f[col[name]], inv);
            double D(string name) => double.Parse(f[col[name]], inv);

            var now = DateTimeOffset.Parse(S("CallTime"), inv, DateTimeStyles.RoundtripKind);
            int weeks = I("WeeksSinceLastDonation");
            double daysCall = D("DaysSinceLastCall");
            double daysAccept = D("DaysSinceLastAccept");
            bool label = S("Accepted") == "1";

            var donor = new DonorCandidate
            {
                DonorId = Guid.Parse(S("DonorId")),
                DisplayName = string.Empty,
                BloodGroup = (BloodGroup)I("DonorGroup"),
                RhFactor = (RhFactor)I("DonorRh"),
                DistanceMeters = D("DistanceMeters"),
                TravelTimeMinutes = I("TravelMinutes"),
                WeeksSinceLastDonation = weeks < 0 ? int.MaxValue : weeks,
                RecentCallCount = I("RecentCalls30d"),
                IsAvailable = true,
                HealthEligible = true,
                Age = I("Age"),
                WeightKg = decimal.Parse(S("WeightKg"), inv),
                History = new DonorHistory
                {
                    PrevCalls = I("PrevCalls"),
                    PrevAccepts = I("PrevAccepts"),
                    PrevDeclines = I("PrevDeclines"),
                    PrevIgnores = I("PrevIgnores"),
                    LastOutcome = I("LastOutcome"),
                    DaysSinceLastCall = daysCall < 0 ? null : daysCall,
                    DaysSinceLastAccept = daysAccept < 0 ? null : daysAccept
                }
            };

            var request = new BloodRequestInput
            {
                RequestId = Guid.Empty,
                HospitalName = string.Empty,
                BloodGroup = (BloodGroup)I("RequestGroup"),
                RhFactor = (RhFactor)I("RequestRh"),
                UnitsNeeded = I("UnitsRemaining"),
                Deadline = now,
                Priority = (RequestPriority)I("Priority")
            };

            list.Add(new Sample(
                Seed: I("Seed"),
                Strategy: S("Strategy"),
                Label: label,
                TrueProbability: D("TrueProbability"),
                HeuristicProbability: CandidateScorer.EstimateProbability(donor, scoringOptions),
                TravelMinutes: donor.TravelTimeMinutes,
                Hour: now.Hour,
                Features: ResponseFeatures.Build(donor, request, now, label)));
        }

        return list;
    }

    private static double[] Predict(MLContext ml, ITransformer model, IDataView data)
        => ml.Data.CreateEnumerable<ProbabilityRow>(model.Transform(data), reuseRowObject: false)
                  .Select(r => (double)r.Probability)
                  .ToArray();

    // =================================================================
    // Cac chi so danh gia
    // =================================================================

    /// <summary>
    /// AUC  : kha nang XEP HANG dung (ai de dong y hon ai). 0,5 = doan mo.
    /// LogLoss, Brier : sai so XAC SUAT, cang thap cang tot.
    /// ECE  : sai lech hieu chinh trung binh - du doan 30% thi thuc te co
    ///        dung khoang 30% khong. Quan trong nhat voi rang buoc C6.
    /// </summary>
    private static Metrics Evaluate(IReadOnlyList<double> p, IReadOnlyList<bool> y)
    {
        int n = p.Count;
        const double eps = 1e-6;

        double logLoss = 0, brier = 0, sumP = 0;
        int pos = 0;

        for (int i = 0; i < n; i++)
        {
            double pi = Math.Clamp(p[i], eps, 1 - eps);
            double yi = y[i] ? 1 : 0;
            logLoss -= yi * Math.Log(pi) + (1 - yi) * Math.Log(1 - pi);
            brier += (p[i] - yi) * (p[i] - yi);
            sumP += p[i];
            if (y[i]) pos++;
        }

        return new Metrics(
            Count: n,
            Auc: Auc(p, y),
            LogLoss: logLoss / n,
            Brier: brier / n,
            MeanPredicted: sumP / n,
            ObservedRate: (double)pos / n,
            Ece: CalibrationBins(p, y, 10).Sum(b => (double)b.Count / n * Math.Abs(b.MeanP - b.Rate)));
    }

    /// <summary>AUC tinh bang tong hang (Mann-Whitney), xu ly gia tri bang nhau.</summary>
    private static double Auc(IReadOnlyList<double> p, IReadOnlyList<bool> y)
    {
        int n = p.Count;
        var order = Enumerable.Range(0, n).OrderBy(i => p[i]).ToArray();

        double rankSumPos = 0;
        long nPos = 0;
        int k = 0;

        while (k < n)
        {
            int j = k;
            while (j + 1 < n && p[order[j + 1]] == p[order[k]]) j++;

            double avgRank = (k + j) / 2.0 + 1;
            for (int t = k; t <= j; t++)
                if (y[order[t]]) { rankSumPos += avgRank; nPos++; }

            k = j + 1;
        }

        long nNeg = n - nPos;
        if (nPos == 0 || nNeg == 0) return double.NaN;
        return (rankSumPos - nPos * (nPos + 1) / 2.0) / ((double)nPos * nNeg);
    }

    /// <summary>Chia [0,1] thanh cac khoang deu, moi khoang tinh du doan TB va ti le thuc te.</summary>
    private static List<(int Bin, double MeanP, double Rate, int Count)> CalibrationBins(
        IReadOnlyList<double> p, IReadOnlyList<bool> y, int bins)
    {
        var sumP = new double[bins];
        var sumY = new double[bins];
        var cnt = new int[bins];

        for (int i = 0; i < p.Count; i++)
        {
            int b = Math.Min((int)(p[i] * bins), bins - 1);
            sumP[b] += p[i];
            sumY[b] += y[i] ? 1 : 0;
            cnt[b]++;
        }

        var result = new List<(int, double, double, int)>();
        for (int b = 0; b < bins; b++)
            if (cnt[b] > 0) result.Add((b, sumP[b] / cnt[b], sumY[b] / cnt[b], cnt[b]));
        return result;
    }

    private static string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
}