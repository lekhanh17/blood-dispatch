// =====================================================================
// BloodDispatch.Simulation / Program.cs
// Chay thu thuat toan dieu phoi tren du lieu that trong co so du lieu.
//
// Chuong trinh nay thay cho bo seed (da chay xong o tuan 1).
// Giu lai file seed cu bang cach doi ten thanh SeedProgram.cs neu can.
// =====================================================================

using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.EntityFrameworkCore;

// Bat buoc phai dat o dau chuong trinh: cua so console mac dinh dung
// bang ma cu nen khong hien duoc tieng Viet co dau.
Console.OutputEncoding = System.Text.Encoding.UTF8;

const string ConnectionString =
    "Server=YUNGLUXX;Database=BloodDispatch;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

// Toc do di chuyen trung binh trong do thi, dung de uoc luong thoi gian.
// Giai doan sau thay bang ma tran thoi gian that tu OSRM / OpenRouteService.
const double UrbanSpeedKmh = 22.0;

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlServer(ConnectionString, x => x.UseNetTopologySuite())
    .Options;

using var db = new AppDbContext(options);

var now = DateTimeOffset.Now;
var hospitals = await db.Hospitals.OrderBy(h => h.Name).ToListAsync();

if (hospitals.Count == 0)
{
    Console.WriteLine("Chưa có dữ liệu. Hãy chạy bộ seed trước.");
    return;
}

Console.WriteLine("=====================================================");
Console.WriteLine("  KỊCH BẢN 1 — Ca thuận lợi");
Console.WriteLine("=====================================================");

await RunScenario(
    hospital: hospitals.First(h => h.Name.Contains("Cho Ray")),
    group: BloodGroup.A,
    rh: RhFactor.Positive,
    units: 8,
    hoursToDeadline: 4,
    priority: RequestPriority.Urgent);

Console.WriteLine();
Console.WriteLine("=====================================================");
Console.WriteLine("  KỊCH BẢN 2 — Nhóm máu hiếm, khả năng không đáp ứng");
Console.WriteLine("=====================================================");

await RunScenario(
    hospital: hospitals.First(h => h.Name.Contains("175")),
    group: BloodGroup.O,
    rh: RhFactor.Negative,
    units: 2,
    hoursToDeadline: 3,
    priority: RequestPriority.Critical);

Console.WriteLine();
Console.WriteLine("Hoàn tất.");


// =====================================================================
// MỘT KỊCH BẢN: chạy thẳng leo thang cho tới khi đủ máu hoặc báo không khả thi
// =====================================================================
async Task RunScenario(
    Hospital hospital, BloodGroup group, RhFactor rh,
    int units, int hoursToDeadline, RequestPriority priority)
{
    var request = new BloodRequestInput
    {
        RequestId = Guid.NewGuid(),
        HospitalName = hospital.Name,
        BloodGroup = group,
        RhFactor = rh,
        UnitsNeeded = units,
        Deadline = now.AddHours(hoursToDeadline),
        Priority = priority
    };

    Console.WriteLine($"Bệnh viện : {hospital.Name}");
    Console.WriteLine($"Cần       : {units} đơn vị {BloodCompatibility.Display(group, rh)}");
    Console.WriteLine($"Hạn chót  : {request.Deadline:HH:mm dd/MM} (còn {hoursToDeadline} giờ)");
    Console.WriteLine($"Ưu tiên   : {priority}");
    Console.WriteLine();

    // Bậc 0 - kiểm tra tồn kho trước khi huy động bất kỳ ai
    int stock = await db.BloodInventories
        .Where(i => i.HospitalId == hospital.Id && i.BloodGroup == group && i.RhFactor == rh)
        .Select(i => i.UnitsAvailable)
        .FirstOrDefaultAsync();

    Console.WriteLine($"[Bậc 0] Tồn kho tại chỗ: {stock} đơn vị");
    if (stock >= units)
    {
        Console.WriteLine("        → Đủ máu trong kho, không cần huy động người hiến.");
        return;
    }

    int remaining = units - stock;
    Console.WriteLine($"        → Thiếu {remaining} đơn vị, bắt đầu huy động.");
    Console.WriteLine();

    // Các bậc leo thang: mỗi bậc nới một ràng buộc mềm
    var ladder = new (int Level, string Label, double RadiusMeters, bool SameGroupOnly)[]
    {
        (1, "Cùng nhóm máu, bán kính 15 km",   15000, true),
        (2, "Mở rộng nhóm tương thích, 15 km", 15000, false),
        (3, "Mở rộng bán kính lên 30 km",      30000, false),
        (4, "Mở rộng bán kính lên 50 km",      50000, false),
    };

    foreach (var step in ladder)
    {
        var pool = await LoadCandidates(hospital, step.RadiusMeters);

        var opt = SolverOptions.ForPriority(priority, step.SameGroupOnly);
        var solver = new DispatchSolver();

        var reqAtStep = new BloodRequestInput
        {
            RequestId = request.RequestId,
            HospitalName = request.HospitalName,
            BloodGroup = request.BloodGroup,
            RhFactor = request.RhFactor,
            UnitsNeeded = remaining,
            Deadline = request.Deadline,
            Priority = request.Priority
        };

        var result = solver.Solve(reqAtStep, pool, opt, now);

        Console.WriteLine($"[Bậc {step.Level}] {step.Label}");
        Console.WriteLine($"        Ứng viên trong bán kính : {result.CandidatePoolSize}");
        Console.WriteLine($"        Đủ điều kiện            : {result.EligibleCount}");
        Console.WriteLine($"        Trạng thái bộ giải      : {result.SolverStatus} ({result.SolverDurationMs} ms)");

        if (result.IsFeasible)
        {
            PrintSelection(result);
            return;
        }

        Console.WriteLine($"        → Không đáp ứng ở bậc này, leo thang.");
        Console.WriteLine();

        // Bac cuoi cung: in bang phan ra ly do
        if (step.Level == ladder[^1].Level)
            PrintInfeasible(result, reqAtStep);
    }
}


// =====================================================================
// Tai ung vien trong ban kinh bang truy van khong gian
// =====================================================================
async Task<List<DonorCandidate>> LoadCandidates(Hospital hospital, double radiusMeters)
{
    var rows = await db.Donors
        .Where(d => d.Location.Distance(hospital.Location) <= radiusMeters)
        .Select(d => new
        {
            d.Id,
            d.BloodGroup,
            d.RhFactor,
            d.DateOfBirth,
            d.WeightKg,
            d.IsAvailable,
            d.HealthEligible,
            d.LastDonationDate,
            d.AddressText,
            Meters = d.Location.Distance(hospital.Location)
        })
        .ToListAsync();

    var donorIds = rows.Select(r => r.Id).ToList();
    var since = now.AddDays(-30);

    // Số lỗi gọi mỗi người nhận trong 30 ngày qua
    var recentCalls = await db.Calls
        .Where(c => donorIds.Contains(c.DonorId) && c.SentAt >= since)
        .GroupBy(c => c.DonorId)
        .Select(g => new { DonorId = g.Key, Count = g.Count() })
        .ToDictionaryAsync(g => g.DonorId, g => g.Count);

    var today = DateOnly.FromDateTime(now.Date);

    return rows.Select(r =>
    {
        double meters = r.Meters;
        double km = meters / 1000.0;
        int travelMinutes = (int)Math.Ceiling(km / UrbanSpeedKmh * 60);

        int weeks = r.LastDonationDate is { } last
            ? (today.DayNumber - last.DayNumber) / 7
            : int.MaxValue;

        int age = today.Year - r.DateOfBirth.Year;
        if (r.DateOfBirth.AddYears(age) > today) age--;

        return new DonorCandidate
        {
            DonorId = r.Id,
            DisplayName = $"{r.Id.ToString()[..8]} ({r.AddressText})",
            BloodGroup = r.BloodGroup,
            RhFactor = r.RhFactor,
            DistanceMeters = meters,
            TravelTimeMinutes = travelMinutes,
            WeeksSinceLastDonation = weeks,
            RecentCallCount = recentCalls.GetValueOrDefault(r.Id),
            IsAvailable = r.IsAvailable,
            HealthEligible = r.HealthEligible,
            Age = age,
            WeightKg = r.WeightKg
        };
    }).ToList();
}


// =====================================================================
// In kết quả
// =====================================================================
void PrintSelection(DispatchResult result)
{
    Console.WriteLine($"        Kỳ vọng gom được        : {result.ExpectedUnits:F2} / yêu cầu {result.RequiredExpectedUnits:F2}");
    Console.WriteLine();
    Console.WriteLine($"        → CHỌN {result.Selected.Count} NGƯỜI ĐỂ GỌI (tổng chi phí {result.TotalCost:F2})");
    Console.WriteLine();

    int i = 1;
    foreach (var s in result.Selected)
    {
        Console.WriteLine($"  {i,2}. {BloodCompatibility.Display(s.Donor.BloodGroup, s.Donor.RhFactor),-3} "
                        + $"điểm {s.Cost,5:F2}  |  {s.Explain()}");
        i++;
    }

    Console.WriteLine();
    Console.WriteLine("        Phân rã chi phí người đầu tiên:");
    var f = result.Selected.FirstOrDefault();
    if (f is not null)
    {
        Console.WriteLine($"          cơ bản           : 1.00");
        Console.WriteLine($"          mệt mỏi tích lũy : {f.FatigueTerm:F2}");
        Console.WriteLine($"          nhóm máu quý     : {f.RarityTerm:F2}");
        Console.WriteLine($"          khoảng cách      : {f.DistanceTerm:F2}");
        Console.WriteLine($"          tắt sẵn sàng     : {f.AvailabilityTerm:F2}");
        Console.WriteLine($"          TỔNG             : {f.Cost:F2}");
    }
}

void PrintInfeasible(DispatchResult result, BloodRequestInput r)
{
    Console.WriteLine("-----------------------------------------------------");
    Console.WriteLine($"  KHÔNG THỂ ĐÁP ỨNG — {r.UnitsNeeded} đơn vị "
                    + $"{BloodCompatibility.Display(r.BloodGroup, r.RhFactor)}, hạn {r.Deadline:HH:mm}");
    Console.WriteLine("-----------------------------------------------------");
    Console.WriteLine($"  Ứng viên xét đến           : {result.CandidatePoolSize}");

    foreach (var kv in result.ExclusionBreakdown.OrderByDescending(k => k.Value))
        Console.WriteLine($"    — {DispatchSolver.DescribeReason(kv.Key),-32}: {kv.Value}");

    Console.WriteLine($"  → Ứng viên khả dụng        : {result.EligibleCount}");
    Console.WriteLine($"  Kỳ vọng tối đa gom được    : {result.ExpectedUnits:F2}");
    Console.WriteLine($"  Mức yêu cầu                : {result.RequiredExpectedUnits:F2}");
    Console.WriteLine();
    Console.WriteLine("  KHUYẾN NGHỊ: yêu cầu điều chuyển từ cơ sở lân cận.");
    Console.WriteLine();

    // Tồn kho các cơ sở khác - thông tin điều phối viên cần để quyết định
    var others = db.BloodInventories
        .Include(i => i.Hospital)
        .Where(i => i.BloodGroup == r.BloodGroup && i.RhFactor == r.RhFactor && i.UnitsAvailable > 0)
        .OrderByDescending(i => i.UnitsAvailable)
        .ToList();

    if (others.Count > 0)
    {
        Console.WriteLine("  Tồn kho các cơ sở khác:");
        foreach (var o in others)
            Console.WriteLine($"    — {o.Hospital.Name,-45}: {o.UnitsAvailable} đơn vị");
    }
    else
    {
        Console.WriteLine("  Không có cơ sở nào còn tồn kho nhóm máu này.");
    }
}