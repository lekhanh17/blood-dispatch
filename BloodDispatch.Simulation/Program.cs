// =====================================================================
// BloodDispatch.Simulation / Program.cs
// BO MO PHONG - so sanh ba chien luoc dieu phoi qua 12 thang ao.
//
// Quy trinh:
//   1. Nap quan the nguoi hien va benh vien tu co so du lieu (mot lan)
//   2. Sinh dong yeu cau mau cho moi lan lap
//   3. Chay ba chien luoc tren CUNG mot dong yeu cau
//   4. Lap lai nhieu lan voi hat ngau nhien khac nhau
//   5. Xuat CSV va in bang tong hop
//
// Toan bo mo phong chay trong bo nho, khong ghi gi xuong co so du lieu.
// =====================================================================

using System.Globalization;
using System.Text;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Simulation.Engine;
using Microsoft.EntityFrameworkCore;

Console.OutputEncoding = Encoding.UTF8;

const string ConnectionString =
    "Server=YUNGLUXX;Database=BloodDispatch;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

// So lan lap de tinh khoang tin cay.
// 10 lan da du de khoang tin cay 95% tach bach giua ba chien luoc.
// Tang len 30 khi chay ban cuoi de dua vao bao cao (chay lau hon ba lan).
const int Repetitions = 10;
const int BaseSeed = 20261020;

var cfg = new SimConfig { Seed = BaseSeed };
var outputDir = Path.Combine(AppContext.BaseDirectory, "ket-qua-mo-phong");
Directory.CreateDirectory(outputDir);

// ---------------------------------------------------------------------
// 1. Nap quan the tu co so du lieu
// ---------------------------------------------------------------------
Console.WriteLine("Đang nạp quần thể từ cơ sở dữ liệu...");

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
        // Khoang cach toi tung benh vien, tinh san mot lan
        var dist = new double[hRows.Count];
        for (int i = 0; i < hRows.Count; i++)
            dist[i] = d.Location.Distance(hRows[i].Location);

        int age = today.Year - d.DateOfBirth.Year;
        if (d.DateOfBirth.AddYears(age) > today) age--;

        // He so ca nhan sinh tu Id nen co dinh va tai lap duoc,
        // giong nhau o ca ba chien luoc.
        var traitRng = new Random(d.Id.GetHashCode());
        double trait = 0.55 + traitRng.NextDouble() * 0.95;   // 0,55 den 1,50

        var donor = new SimDonor
        {
            Id = d.Id,
            Group = d.BloodGroup,
            Rh = d.RhFactor,
            Age = age,
            WeightKg = d.WeightKg,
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
Console.WriteLine();

// ---------------------------------------------------------------------
// 2. Chay mo phong
// ---------------------------------------------------------------------
var strategies = new IDispatchStrategy[]
{
    new MassTextStrategy(),
    new NearestStrategy(),
    new OptimizedStrategy()
};

var allMetrics = new List<StrategyMetrics>();
var detailRows = new List<string>
{
    "LanLap,ChienLuoc,MaYeuCau,NhomHiem,SoDonViCan,SoDonViThu,SoLoiGoi,SoDot,PhutGiaiQuyet,DapUng"
};

var startDate = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(7));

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
        var (metrics, outcomes) = engine.Run(strategy, seed);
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
// 3. Xuat CSV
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
// 4. In bang tong hop
// ---------------------------------------------------------------------
Console.WriteLine("=========================================================================");
Console.WriteLine($"  KẾT QUẢ MÔ PHỎNG — {cfg.Months} tháng ảo, {Repetitions} lần lặp");
Console.WriteLine("=========================================================================");
Console.WriteLine();

Console.WriteLine($"{"Chỉ số",-38}{"B1 Hàng loạt",14}{"B2 Gần nhất",14}{"A Tối ưu",14}");
Console.WriteLine(new string('-', 80));

PrintRow("Tỉ lệ đáp ứng đúng hạn (%)", m => m.FulfillmentRate, "F1");
PrintRow("Tỉ lệ đáp ứng nhóm hiếm (%)", m => m.RareFulfillmentRate, "F1");
PrintRow("Thời gian đáp ứng trung vị (phút)", m => m.MedianResolveMinutes, "F0");
PrintRow("Số lời gọi trên mỗi đơn vị máu", m => m.CallsPerUnit, "F2");
PrintRow("Tỉ lệ người hiến bỏ cuộc (%)", m => m.ChurnRate, "F2");
PrintRow("Đơn vị O dùng cho bệnh nhân khác", m => m.OUnitsForNonOPatient, "F0");

Console.WriteLine();
Console.WriteLine($"Đã xuất: {summaryPath}");
Console.WriteLine($"Đã xuất: {detailPath}");
Console.WriteLine();
Console.WriteLine("Hoàn tất.");


// ---------------------------------------------------------------------
void PrintRow(string label, Func<StrategyMetrics, double> pick, string fmt)
{
    var byStrategy = allMetrics.GroupBy(m => m.Strategy).ToDictionary(g => g.Key, g => g.ToList());

    string Cell(string name)
    {
        if (!byStrategy.TryGetValue(name, out var list)) return "-";
        double mean = list.Average(pick);
        double sd = StdDev(list.Select(pick).ToList());
        double ci = 1.96 * sd / Math.Sqrt(list.Count);
        return $"{mean.ToString(fmt, CultureInfo.InvariantCulture)} ±{ci.ToString("F1", CultureInfo.InvariantCulture)}";
    }

    Console.WriteLine($"{label,-38}{Cell("B1-NhanTinHangLoat"),14}{Cell("B2-GoiNguoiGanNhat"),14}{Cell("A-ThuatToanToiUu"),14}");
}

static double StdDev(List<double> xs)
{
    if (xs.Count < 2) return 0;
    double mean = xs.Average();
    return Math.Sqrt(xs.Sum(x => (x - mean) * (x - mean)) / (xs.Count - 1));
}