// =====================================================================
// BloodDispatch.Simulation / Program.cs
// BỘ MÔ PHỎNG - so sánh ba cách điều phối qua 12 tháng ảo.
//
// Quy trình:
//   1. Nạp quần thể người hiến và bệnh viện từ cơ sở dữ liệu (một lần)
//   2. Sinh dòng yêu cầu máu cho mỗi lần lặp
//   3. Chạy ba chiến lược trên CÙNG một dòng yêu cầu
//   4. Lặp lại nhiều lần với hạt ngẫu nhiên khác nhau
//   5. Xuất CSV và in bảng tổng hợp
//
// Kèm theo: ghi lại TỪNG lời gọi (đặc trưng + kết quả) vào
// du-lieu-huan-luyen/calls.csv - dữ liệu huấn luyện mô hình dự đoán
// xác suất phản hồi. Tắt bằng ExportTrainingData = false.
//
// Chế độ huấn luyện:  BloodDispatch.Simulation.exe train
//   Đọc calls.csv, huấn luyện hồi quy logistic + FastTree, so với công
//   thức tay, lưu mô hình vào mo-hinh/. Không chạy mô phỏng.
//
// Chiến lược A được chạy với nhiều mức hệ số an toàn alpha, cho cả công
// thức tay lẫn mô hình học máy (cần mo-hinh/response-model.zip), để so
// hai cách ước lượng ở CÙNG mức làm phiền. Kết quả: so-sanh-alpha.csv.
// =====================================================================

using System.Globalization;
using System.Text;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using BloodDispatch.Simulation.Engine;
using BloodDispatch.Simulation.Training;
using Microsoft.EntityFrameworkCore;

Console.OutputEncoding = Encoding.UTF8;

// ---------------------------------------------------------------------
// Chế độ huấn luyện mô hình (không chạy mô phỏng)
// ---------------------------------------------------------------------
if (args.Length > 0 && args[0] == "train")
{
    var csv = args.Length > 1
        ? args[1]
        : Path.Combine(AppContext.BaseDirectory, "du-lieu-huan-luyen", "calls.csv");

    ResponseModelTrainer.Run(csv, Path.Combine(AppContext.BaseDirectory, "mo-hinh"));
    return;
}

const string ConnectionString =
    "Server=YUNGLUXX;Database=BloodDispatch;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

// Số lần lặp để tính khoảng tin cậy.
// 10 lần đã đủ để khoảng tin cậy 95% tách bạch giữa ba chiến lược.
// Tăng lên 30 khi chạy bản cuối để đưa vào báo cáo (chạy lâu hơn ba lần).
const int Repetitions = 10;
const int BaseSeed = 20261020;

// Ghi dữ liệu huấn luyện trong lúc mô phỏng. Không làm thay đổi kết quả
// mô phỏng: chỉ đọc trạng thái, không rút thêm số ngẫu nhiên nào.
// Đã có dữ liệu rồi thì để false, tránh ghi đè calls.csv bằng dữ liệu
// lẫn cả các biến thể học máy.
const bool ExportTrainingData = false;

// So sánh thêm các biến thể A dùng mô hình học máy (cần file mô hình).
const bool CompareMachineLearning = true;

var cfg = new SimConfig { Seed = BaseSeed };
var outputDir = Path.Combine(AppContext.BaseDirectory, "ket-qua-mo-phong");
Directory.CreateDirectory(outputDir);

// ---------------------------------------------------------------------
// 1. Nạp số liệu từ cơ sở dữ liệu
// ---------------------------------------------------------------------
Console.WriteLine("Đang nạp số liệu từ cơ sở dữ liệu...");

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlServer(ConnectionString, x => x.UseNetTopologySuite())
    .Options;

List<SimHospital> hospitals;
List<SimDonor> donors;

using (var db = new AppDbContext(options))
{
    var hRows = await db.Hospitals.OrderBy(h => h.Name).ToListAsync();
    hospitals = hRows.Select((h, i) => new SimHospital
    {
        Index = i,
        Id = h.Id,
        Name = h.Name
    }).ToList();

    var dRows = await db.Donors.ToListAsync();

    var today = DateOnly.FromDateTime(DateTime.Today);
    donors = new List<SimDonor>(dRows.Count);

    foreach (var d in dRows)
    {
        // Khoảng cách tới từng bệnh viện (MÉT), tính sẵn một lần.
        //
        // KHÔNG dùng d.Location.Distance(...) ở đây: phép tính này chạy
        // trong bộ nhớ bằng NetTopologySuite, mà NTS tính khoảng cách
        // PHẲNG theo đơn vị của tọa độ - tức là ĐỘ, không phải mét
        // (0,1 độ ≈ 11 km bị hiểu thành 0,1 m). Chỉ khi phép Distance nằm
        // trong truy vấn LINQ gửi xuống SQL Server thì mới thành STDistance
        // và ra mét - đó là lý do API tính đúng còn mô phỏng thì không.
        var dist = new double[hRows.Count];
        for (int i = 0; i < hRows.Count; i++)
            dist[i] = HaversineMeters(
                d.Location.Y, d.Location.X,
                hRows[i].Location.Y, hRows[i].Location.X);

        int age = today.Year - d.DateOfBirth.Year;
        if (d.DateOfBirth.AddYears(age) > today) age--;

        // Hệ số cá nhân sinh từ Id nên cố định và tái lập được,
        // giống nhau ở cả ba chiến lược.
        var traitRng = new Random(d.Id.GetHashCode());
        double trait = 0.55 + traitRng.NextDouble() * 0.95;   // 0,55 đến 1,50

        var donor = new SimDonor
        {
            Id = d.Id,
            Group = d.BloodGroup,
            Rh = d.RhFactor,
            Age = age,
            WeightKg = d.WeightKg,
            Gender = d.Gender,
            HealthEligible = d.HealthEligible,
            DistanceMeters = dist,
            Trait = trait,
            InitialLastDonation = d.LastDonationDate
        };
        donor.LastDonation = d.LastDonationDate;
        donors.Add(donor);
    }
}

Console.WriteLine($"  Bệnh viện : {hospitals.Count}");
Console.WriteLine($"  Người hiến: {donors.Count}");

// Kiểm tra nhanh đơn vị khoảng cách: TP.HCM rộng vài chục km, nên
// khoảng cách trung bình phải cỡ 5-20 km, không phải vài mét.
double avgKm = donors.Average(x => x.DistanceMeters.Min()) / 1000.0;
double avgTravel = donors.Average(x =>
    Enumerable.Range(0, hospitals.Count).Min(i => x.TravelMinutesTo(i, cfg.UrbanSpeedKmh)));
Console.WriteLine($"  Khoảng cách TB tới bệnh viện gần nhất: {avgKm:F1} km, {avgTravel:F0} phút");
Console.WriteLine();

// ---------------------------------------------------------------------
// 2. Chạy mô phỏng
// ---------------------------------------------------------------------
var strategies = new List<IDispatchStrategy>
{
    new MassTextStrategy(),
    new NearestStrategy()
};

// ---------------------------------------------------------------------
// CẤU HÌNH CHỐT
//
// Công thức tay (A gốc) so với học máy đã hiệu chỉnh:
//   - Học máy: alpha x 0,5, lambda 2 = 3, gọi dự phòng theo khoảng cách.
//
// Các thí nghiệm đã chạy để chọn cấu hình này (ghi trong báo cáo):
//   1. Quét alpha  : x0,4 / 0,5 / 0,6 / 0,7  -> chọn x0,5
//   2. Quét lambda 2: 2 / 3 / 4 / 6          -> chọn 3 (giảm nhóm O,
//                     không tăng bỏ cuộc; 4 và 6 làm bỏ cuộc tăng)
//   3. Cách gọi dự phòng: gần nhất / nới C6  -> giữ gần nhất (nới C6 làm
//                     đáp ứng giảm 1 điểm, không giảm được nhóm O)
// Muốn chạy lại thí nghiệm nào thì thêm dòng vào mảng dưới.
// ---------------------------------------------------------------------
var variants = new (string Name, bool UseMl, double AlphaScale, double? Rarity, FallbackMode Fallback)[]
{
    ("A-ThuatToanToiUu", false, 1.0, null, FallbackMode.Nearest),   // công thức tay
    ("A-HocMay",         true,  0.5, 3.0,  FallbackMode.Nearest),   // học máy đã hiệu chỉnh
};

var modelPath = Path.Combine(AppContext.BaseDirectory, "mo-hinh", "response-model.zip");
using var mlEstimator = CompareMachineLearning && File.Exists(modelPath)
    ? new MlProbabilityEstimator(modelPath, "FastTree")
    : null;

if (mlEstimator is not null)
    Console.WriteLine($"Đã nạp mô hình: {modelPath}");
else if (CompareMachineLearning)
    Console.WriteLine($"Không thấy {modelPath} - bỏ qua các biến thể học máy. Chạy chế độ train trước.");

foreach (var v in variants)
{
    if (v.UseMl && mlEstimator is null) continue;
    strategies.Add(new OptimizedStrategy(
        v.Name,
        v.UseMl ? mlEstimator : null,
        alphaScale: v.AlphaScale,
        rarityWeight: v.Rarity,
        fallback: v.Fallback));
}
Console.WriteLine();

var allMetrics = new List<StrategyMetrics>();
var detailRows = new List<string>
{
    "LanLap,ChienLuoc,MaYeuCau,NhomHiem,SoDonViCan,SoDonViThu,SoLoiGoi,SoDot,PhutGiaiQuyet,DapUng"
};

var startDate = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(7));

var trainingPath = Path.Combine(AppContext.BaseDirectory, "du-lieu-huan-luyen", "calls.csv");
using var trainingWriter = ExportTrainingData ? new TrainingDataWriter(trainingPath) : null;
Action<CallRecord>? onCall = trainingWriter is null ? null : trainingWriter.Write;

var totalWatch = System.Diagnostics.Stopwatch.StartNew();

for (int rep = 0; rep < Repetitions; rep++)
{
    int seed = BaseSeed + rep;
    var repCfg = new SimConfig { Seed = seed };

    var requests = RequestGenerator.Generate(repCfg, hospitals.Count, startDate);
    var engine = new SimulationEngine(repCfg, donors, requests);

    Console.WriteLine($"Lần lặp {rep + 1}/{Repetitions}  ({requests.Count} yêu cầu)");

    foreach (var strategy in strategies)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (metrics, outcomes) = engine.Run(strategy, seed, onCall);
        watch.Stop();

        Console.WriteLine(
            $"    {strategy.Name,-22} {watch.Elapsed.TotalSeconds,6:F1} giây" +
            $"   đáp ứng {metrics.FulfillmentRate,5:F1}%" +
            $"   {metrics.CallsPerUnit,6:F2} lời gọi/đơn vị" +
            $"   bỏ cuộc {metrics.ChurnRate,5:F2}%");

        allMetrics.Add(metrics);

        foreach (var o in outcomes)
        {
            detailRows.Add(string.Join(",",
                rep + 1,
                strategy.Name,
                o.RequestId,
                o.IsRare ? 1 : 0,
                o.UnitsNeeded,
                o.UnitsCollected,
                o.CallsSent,
                o.Rounds,
                o.MinutesToResolve.ToString("F1", CultureInfo.InvariantCulture),
                o.Fulfilled ? 1 : 0));
        }
    }

}

totalWatch.Stop();
Console.WriteLine();
Console.WriteLine($"Tổng thời gian mô phỏng: {totalWatch.Elapsed.TotalMinutes:F1} phút");
Console.WriteLine();

// ---------------------------------------------------------------------
// 3. Xuất CSV
// ---------------------------------------------------------------------
var summaryRows = new List<string>
{
    "ChienLuoc,HatNgauNhien,TiLeDapUng,TiLeDapUngNhomHiem,SoLoiGoiMoiDonVi," +
    "ThoiGianTrungVi,TiLeBoCuoc,SoDonViOChoBenhNhanKhongPhaiO,TongLoiGoi,TongDonViThu"
};

foreach (var m in allMetrics)
{
    summaryRows.Add(string.Join(",",
        m.Strategy,
        m.Seed,
        m.FulfillmentRate.ToString("F2", CultureInfo.InvariantCulture),
        m.RareFulfillmentRate.ToString("F2", CultureInfo.InvariantCulture),
        m.CallsPerUnit.ToString("F3", CultureInfo.InvariantCulture),
        m.MedianResolveMinutes.ToString("F1", CultureInfo.InvariantCulture),
        m.ChurnRate.ToString("F2", CultureInfo.InvariantCulture),
        m.OUnitsForNonOPatient,
        m.TotalCalls,
        m.TotalUnitsCollected));
}

var summaryPath = Path.Combine(outputDir, "tong-hop.csv");
var detailPath = Path.Combine(outputDir, "chi-tiet-yeu-cau.csv");

await File.WriteAllLinesAsync(summaryPath, summaryRows, Encoding.UTF8);
await File.WriteAllLinesAsync(detailPath, detailRows, Encoding.UTF8);

// ---------------------------------------------------------------------
// 4. In bảng tổng hợp
// ---------------------------------------------------------------------
Console.WriteLine("=========================================================================");
Console.WriteLine($"  KẾT QUẢ MÔ PHỎNG — {cfg.Months} tháng ảo, {Repetitions} lần lặp");
Console.WriteLine("=========================================================================");
Console.WriteLine();

// Mỗi chiến lược một dòng: nhiều biến thể alpha thì bảng ngang sẽ quá rộng.
Console.WriteLine(
    $"{"Chiến lược",-20}{"Đáp ứng %",13}{"Lời gọi/đv",13}{"Bỏ cuộc %",13}" +
    $"{"O khác nhóm",13}{"TG trung vị",13}{"Tổng đv",11}{"Tổng gọi",11}");
Console.WriteLine(new string('-', 107));

var paretoRows = new List<string>
{
    "ChienLuoc,CachUocLuong,HeSoAlpha,TrongSoQuyHiem,CachDuPhong,TiLeDapUng,CI95,SoLoiGoiMoiDonVi,TiLeBoCuoc,DonViOKhacNhom,ThoiGianTrungVi"
};

foreach (var st in strategies)
{
    var list = allMetrics.Where(m => m.Strategy == st.Name).ToList();
    if (list.Count == 0) continue;

    string Cell(Func<StrategyMetrics, double> pick, string fmt)
    {
        double mean = list.Average(pick);
        double ci = 1.96 * StdDev(list.Select(pick).ToList()) / Math.Sqrt(list.Count);
        return $"{mean.ToString(fmt, CultureInfo.InvariantCulture)} ±{ci.ToString("F1", CultureInfo.InvariantCulture)}";
    }

    Console.WriteLine(
        $"{st.Name,-20}" +
        $"{Cell(m => m.FulfillmentRate, "F1"),13}" +
        $"{Cell(m => m.CallsPerUnit, "F2"),13}" +
        $"{Cell(m => m.ChurnRate, "F2"),13}" +
        $"{list.Average(m => m.OUnitsForNonOPatient),13:F0}" +
        $"{list.Average(m => m.MedianResolveMinutes),13:F0}" +
        $"{list.Average(m => m.TotalUnitsCollected),11:F0}" +
        $"{list.Average(m => m.TotalCalls),11:F0}");

    // Dữ liệu vẽ đường cong "đáp ứng theo số lời gọi" cho báo cáo
    var opt = st as OptimizedStrategy;
    string method = opt is null ? "DoiChung" : opt.UsesMachineLearning ? "HocMay" : "CongThuc";
    double scale = opt?.AlphaScale ?? 0;
    double rarity = opt?.RarityWeight ?? (opt is null ? 0 : 2.0);
    var inv = CultureInfo.InvariantCulture;
    paretoRows.Add(string.Join(",",
        st.Name, method, scale.ToString(inv), rarity.ToString(inv),
        opt is null ? "" : opt.Fallback == FallbackMode.Relaxed ? "NoiC6" : "GanNhat",
        list.Average(m => m.FulfillmentRate).ToString("F2", inv),
        (1.96 * StdDev(list.Select(m => m.FulfillmentRate).ToList()) / Math.Sqrt(list.Count)).ToString("F2", inv),
        list.Average(m => m.CallsPerUnit).ToString("F3", inv),
        list.Average(m => m.ChurnRate).ToString("F2", inv),
        list.Average(m => m.OUnitsForNonOPatient).ToString("F1", inv),
        list.Average(m => m.MedianResolveMinutes).ToString("F1", inv)));
}

// Chẩn đoán: bao nhiêu đợt bộ giải báo không khả thi, và bao nhiêu lời
// gọi tới người nhóm O (cho bệnh nhân khác nhóm) rơi vào các đợt đó.
Console.WriteLine();
Console.WriteLine("Đợt không khả thi và lời gọi nhóm O cho bệnh nhân khác nhóm:");
Console.WriteLine($"  {"Chiến lược",-20}{"Đợt KKT",22}{"Gọi O (tổng)",16}{"Gọi O ở đợt KKT",20}");
foreach (var st in strategies.OfType<OptimizedStrategy>())
{
    double pctRounds = st.TotalRounds == 0 ? 0 : 100.0 * st.FallbackRounds / st.TotalRounds;
    double pctO = st.TotalONonOCalls == 0 ? 0 : 100.0 * st.FallbackONonOCalls / st.TotalONonOCalls;
    Console.WriteLine(
        $"  {st.Name,-20}" +
        $"{$"{st.FallbackRounds:N0}/{st.TotalRounds:N0} ({pctRounds:F1}%)",22}" +
        $"{st.TotalONonOCalls,16:N0}" +
        $"{$"{st.FallbackONonOCalls:N0} ({pctO:F1}%)",20}");
}

var paretoPath = Path.Combine(outputDir, "so-sanh-alpha.csv");
await File.WriteAllLinesAsync(paretoPath, paretoRows, Encoding.UTF8);

Console.WriteLine();
Console.WriteLine($"Đã xuất: {summaryPath}");
Console.WriteLine($"Đã xuất: {detailPath}");
Console.WriteLine($"Đã xuất: {paretoPath}");
if (trainingWriter is not null)
    Console.WriteLine($"Đã xuất: {trainingPath}  ({trainingWriter.Rows:N0} lời gọi)");
Console.WriteLine();
Console.WriteLine("Hoàn tất.");


// ---------------------------------------------------------------------
// Khoảng cách trên mặt cầu giữa hai tọa độ (vĩ độ, kinh độ), đơn vị mét.
// Sai khác với STDistance của SQL Server (tính trên ellipsoid) dưới 0,5%.
static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
{
    const double EarthRadius = 6_371_000;
    double rad = Math.PI / 180;
    double dLat = (lat2 - lat1) * rad;
    double dLon = (lon2 - lon1) * rad;
    double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
             + Math.Cos(lat1 * rad) * Math.Cos(lat2 * rad)
             * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
    return 2 * EarthRadius * Math.Asin(Math.Sqrt(a));
}

static double StdDev(List<double> xs)
{
    if (xs.Count < 2) return 0;
    double mean = xs.Average();
    return Math.Sqrt(xs.Sum(x => (x - mean) * (x - mean)) / (xs.Count - 1));
}