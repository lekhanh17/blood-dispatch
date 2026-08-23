// =====================================================================
// BloodDispatch.Simulation / Program.cs
// Bo seed du lieu gia lap cho dia ban TP.HCM  (ban da sua)
//
// TRUOC KHI CHAY:
//   1. Tham chieu: BloodDispatch.Simulation --> BloodDispatch.Infrastructure
//   2. Sua ConnectionString ben duoi cho khop may cua ban
//   3. Kiem tra lai toa do benh vien tren Google Maps va chinh cho chinh xac
// =====================================================================

using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

const string ConnectionString =
    "Server=YUNGLUXX;Database=BloodDispatch;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

const int DonorCount = 1500;
const int RandomSeed = 20260811;   // co dinh de ket qua tai lap duoc
const int BatchSize = 500;
const int MinGapDays = 84;         // 12 tuan - tra Thong tu 26/2013/TT-BYT de xac nhan
const int MinAge = 18;
const int MaxAge = 60;

// Hat ngau nhien co dinh la bat buoc voi de tai nghien cuu:
// moi lan chay lai phai ra dung bo du lieu cu, neu khong ket qua
// mo phong trong bao cao khong the kiem chung lai duoc.
var rng = new Random(RandomSeed);

var geometryFactory = NetTopologySuite.NtsGeometryServices.Instance
    .CreateGeometryFactory(srid: 4326);

var options = new DbContextOptionsBuilder<AppDbContext>()
    .UseSqlServer(ConnectionString, x => x.UseNetTopologySuite())
    .Options;

using var db = new AppDbContext(options);

// ---------------------------------------------------------------------
// 0. XOA DU LIEU CU
// Dung ExecuteDeleteAsync: xoa thang duoi CSDL, khong nap thuc the
// vao bo nho. Thu tu xoa phai ton trong khoa ngoai.
// ---------------------------------------------------------------------

Console.WriteLine("Dang xoa du lieu cu...");
await db.Calls.ExecuteDeleteAsync();
await db.DecisionLogs.ExecuteDeleteAsync();
await db.CallRounds.ExecuteDeleteAsync();
await db.Donations.ExecuteDeleteAsync();
await db.BloodRequests.ExecuteDeleteAsync();
await db.BloodInventories.ExecuteDeleteAsync();
await db.Devices.ExecuteDeleteAsync();
await db.Donors.ExecuteDeleteAsync();
await db.Hospitals.ExecuteDeleteAsync();

// ---------------------------------------------------------------------
// 1. BENH VIEN
// Toa do gan dung - hay mo Google Maps kiem tra va chinh lai cho chinh xac
// ---------------------------------------------------------------------

var hospitalData = new (string Name, string Address, double Lat, double Lon)[]
{
    ("Benh vien Truyen mau Huyet hoc TP.HCM", "118 Hong Bang, Quan 5",      10.7540, 106.6540),
    ("Benh vien Cho Ray",                     "201B Nguyen Chi Thanh, Q.5", 10.7556, 106.6595),
    ("Benh vien Nhan dan 115",                "527 Su Van Hanh, Quan 10",   10.7710, 106.6670),
    ("Benh vien Tu Du",                       "284 Cong Quynh, Quan 1",     10.7660, 106.6860),
    ("Benh vien Quan y 175",                  "786 Nguyen Kiem, Go Vap",    10.8180, 106.6790),
};

var hospitals = hospitalData.Select(h => new Hospital
{
    Id = Guid.NewGuid(),
    Name = h.Name,
    AddressText = h.Address,
    Location = geometryFactory.CreatePoint(new Coordinate(h.Lon, h.Lat)),
    Phone = "028" + rng.Next(1000000, 9999999)
}).ToList();

db.Hospitals.AddRange(hospitals);
await db.SaveChangesAsync();
Console.WriteLine($"Da tao {hospitals.Count} benh vien.");

// ---------------------------------------------------------------------
// 2. CUM DAN CU
// Nguoi hien tap trung quanh cac khu dan cu, khong rai deu khap ban do.
// Trong so phan anh mat do dan cu tuong doi giua cac quan.
// ---------------------------------------------------------------------

var districts = new (string Name, double Lat, double Lon, double Weight)[]
{
    ("Quan 1",        10.7756, 106.7019, 0.08),
    ("Quan 3",        10.7841, 106.6839, 0.07),
    ("Quan 5",        10.7540, 106.6670, 0.08),
    ("Quan 7",        10.7290, 106.7210, 0.09),
    ("Quan 8",        10.7240, 106.6280, 0.09),
    ("Quan 10",       10.7729, 106.6674, 0.08),
    ("Binh Thanh",    10.8039, 106.7100, 0.12),
    ("Tan Binh",      10.8010, 106.6520, 0.11),
    ("Go Vap",        10.8380, 106.6650, 0.12),
    ("TP Thu Duc",    10.8500, 106.7700, 0.16),
};

var districtCdf = BuildCdf(districts.Select(d => d.Weight).ToArray());

// ---------------------------------------------------------------------
// 3. NGUOI HIEN
// Ti le ABO tham khao cho nguoi Viet Nam. Rh am chiem khoang 0,1% dan so
// (Vien Huyet hoc - Truyen mau Trung uong). Hay tra cuu nguon chinh thuc
// va trich dan chinh xac trong bao cao.
// ---------------------------------------------------------------------

var bloodGroups = new (BloodGroup Group, double Weight)[]
{
    (BloodGroup.O,  0.45),
    (BloodGroup.B,  0.30),
    (BloodGroup.A,  0.20),
    (BloodGroup.AB, 0.05),
};

var bloodCdf = BuildCdf(bloodGroups.Select(b => b.Weight).ToArray());

const double RhNegativeRate = 0.001;   // 0,1% dan so
const double RepeatDonorRate = 0.63;   // tren 63% la nguoi hien nhac lai
const double AvailableRate = 0.85;     // ti le bat trang thai san sang
const double HealthEligibleRate = 0.95;

var today = DateOnly.FromDateTime(new DateTime(2026, 8, 11));
var now = new DateTimeOffset(2026, 8, 11, 0, 0, 0, TimeSpan.Zero);

var donors = new List<Donor>(DonorCount);

for (int i = 0; i < DonorCount; i++)
{
    var d = districts[PickIndex(districtCdf, rng)];

    // Lech chuan 0,015 do ~ 1,6 km: nguoi hien phan tan quanh tam quan
    double lat = NextGaussian(rng, d.Lat, 0.015);
    double lon = NextGaussian(rng, d.Lon, 0.015);

    var group = bloodGroups[PickIndex(bloodCdf, rng)].Group;
    var rh = rng.NextDouble() < RhNegativeRate ? RhFactor.Negative : RhFactor.Positive;

    // SUA LOI: dung AddYears thay vi nhan 365 ngay.
    // Cach cu (age * 365) sinh ra nguoi 17,98 tuoi - vi pham rang buoc do tuoi.
    int age = rng.Next(MinAge, MaxAge + 1);
    var dob = today.AddYears(-age).AddDays(-rng.Next(0, 365));

    var gender = rng.NextDouble() < 0.52 ? Gender.Male : Gender.Female;
    decimal weight = gender == Gender.Male
        ? Math.Round((decimal)NextGaussian(rng, 65, 8), 1)
        : Math.Round((decimal)NextGaussian(rng, 54, 7), 1);
    weight = Math.Clamp(weight, 45m, 95m);

    // Nguoi hien nhac lai co ngay hien gan nhat trong vong 400 ngay qua.
    // Nguoi hien lan dau de null - ho khong bi rang buoc gian cach.
    DateOnly? lastDonation = rng.NextDouble() < RepeatDonorRate
        ? today.AddDays(-rng.Next(1, 400))
        : null;

    // Neu ngay hien gan nhat roi vao truoc sinh nhat 18 thi bo, coi nhu chua hien
    if (lastDonation is { } ld && ld < dob.AddYears(MinAge))
        lastDonation = null;

    donors.Add(new Donor
    {
        Id = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        BloodGroup = group,
        RhFactor = rh,
        DateOfBirth = dob,
        Gender = gender,
        WeightKg = weight,
        Location = geometryFactory.CreatePoint(new Coordinate(lon, lat)),
        AddressText = $"{d.Name}, TP.HCM",
        IsAvailable = rng.NextDouble() < AvailableRate,
        HealthEligible = rng.NextDouble() < HealthEligibleRate,
        LastDonationDate = lastDonation,
        CreatedAt = now.AddDays(-rng.Next(1, 900)),
        UpdatedAt = now
    });
}

// Chen theo lo de tranh tao mot transaction qua lon
for (int i = 0; i < donors.Count; i += BatchSize)
{
    db.Donors.AddRange(donors.Skip(i).Take(BatchSize));
    await db.SaveChangesAsync();
    Console.WriteLine($"Da chen {Math.Min(i + BatchSize, donors.Count)}/{donors.Count} nguoi hien...");
}

// ---------------------------------------------------------------------
// 4. LICH SU HIEN MAU
// Sinh cac lan hien khop voi LastDonationDate cua tung nguoi hien.
// Lan gan nhat dung bang LastDonationDate, cac lan truoc lui ve qua khu
// cach nhau toi thieu 12 tuan theo quy dinh khoang cach giua hai lan hien.
// ---------------------------------------------------------------------

// Ti le the tich: khoang 68% don vi dat chuan tu 350ml tro len (bao cao 2024)
var volumes = new (int Ml, double Weight)[] { (250, 0.32), (350, 0.53), (450, 0.15) };
var volumeCdf = BuildCdf(volumes.Select(v => v.Weight).ToArray());

var donations = new List<Donation>();

foreach (var donor in donors.Where(d => d.LastDonationDate != null))
{
    var eighteenth = donor.DateOfBirth.AddYears(MinAge);
    var date = donor.LastDonationDate!.Value;

    // Phan bo so lan da hien: phan lon 1-3 lan, mot thieu so la nguoi hien thuong xuyen
    int times = rng.NextDouble() switch
    {
        < 0.45 => 1,
        < 0.72 => 2,
        < 0.87 => 3,
        < 0.95 => rng.Next(4, 7),
        _ => rng.Next(7, 13)
    };

    for (int k = 0; k < times; k++)
    {
        if (date < eighteenth) break;   // khong the hien truoc tuoi 18

        donations.Add(new Donation
        {
            Id = Guid.NewGuid(),
            DonorId = donor.Id,
            HospitalId = hospitals[rng.Next(hospitals.Count)].Id,
            BloodRequestId = null,      // hien tu nguyen, khong theo loi goi
            DonatedAt = new DateTimeOffset(
                date.ToDateTime(new TimeOnly(rng.Next(7, 17), rng.Next(0, 60))),
                TimeSpan.FromHours(7)), // gio Viet Nam
            VolumeMl = volumes[PickIndex(volumeCdf, rng)].Ml
        });

        // Lui ve lan hien truoc do: toi thieu 12 tuan, thuc te thuong cach lau hon
        date = date.AddDays(-(MinGapDays + rng.Next(0, 300)));
    }
}

for (int i = 0; i < donations.Count; i += BatchSize)
{
    db.Donations.AddRange(donations.Skip(i).Take(BatchSize));
    await db.SaveChangesAsync();
    Console.WriteLine($"Da chen {Math.Min(i + BatchSize, donations.Count)}/{donations.Count} lan hien...");
}

// ---------------------------------------------------------------------
// 5. TON KHO MAU
// Muc ton kho co y de thap voi nhom hiem, de kich hoat thang leo thang
// khi thu nghiem thuat toan.
// ---------------------------------------------------------------------

var inventories = new List<BloodInventory>();

foreach (var h in hospitals)
{
    foreach (var (group, _) in bloodGroups)
    {
        foreach (var rh in new[] { RhFactor.Positive, RhFactor.Negative })
        {
            int units = rh == RhFactor.Negative
                ? rng.Next(0, 3)        // nhom hiem gan nhu khong co san
                : group == BloodGroup.O
                    ? rng.Next(5, 40)
                    : rng.Next(3, 25);

            inventories.Add(new BloodInventory
            {
                Id = Guid.NewGuid(),
                HospitalId = h.Id,
                BloodGroup = group,
                RhFactor = rh,
                UnitsAvailable = units,
                UpdatedAt = now
            });
        }
    }
}

db.BloodInventories.AddRange(inventories);
await db.SaveChangesAsync();
Console.WriteLine($"Da tao {inventories.Count} ban ghi ton kho.");

// ---------------------------------------------------------------------
// 6. THONG KE
// ---------------------------------------------------------------------

Console.WriteLine();
Console.WriteLine("===== THONG KE DU LIEU DA SINH =====");
Console.WriteLine($"Benh vien        : {hospitals.Count}");
Console.WriteLine($"Nguoi hien       : {donors.Count}");
Console.WriteLine($"Lan hien mau     : {donations.Count}");
Console.WriteLine($"Ban ghi ton kho  : {inventories.Count}");
Console.WriteLine();

Console.WriteLine("Phan bo nhom mau:");
foreach (var g in donors.GroupBy(x => new { x.BloodGroup, x.RhFactor })
                        .OrderByDescending(x => x.Count()))
{
    string sign = g.Key.RhFactor == RhFactor.Positive ? "+" : "-";
    double pct = 100.0 * g.Count() / donors.Count;
    Console.WriteLine($"  {g.Key.BloodGroup,-2}{sign}  {g.Count(),5}  ({pct:F2}%)");
}

Console.WriteLine();
int rhNeg = donors.Count(x => x.RhFactor == RhFactor.Negative);
Console.WriteLine($"Rh am            : {rhNeg} nguoi ({100.0 * rhNeg / donors.Count:F2}%)");
Console.WriteLine($"Dang san sang    : {donors.Count(x => x.IsAvailable)}");
Console.WriteLine($"Da tung hien     : {donors.Count(x => x.LastDonationDate != null)}");
Console.WriteLine($"Du dieu kien SK  : {donors.Count(x => x.HealthEligible)}");

// ---------------------------------------------------------------------
// 7. TU KIEM TRA TINH HOP LE
// Ba phep kiem tra nay phai deu dat. Chup lai ket qua de dua vao
// chuong kiem thu cua bao cao.
// ---------------------------------------------------------------------

Console.WriteLine();
Console.WriteLine("===== TU KIEM TRA =====");

int underAge = donors.Count(x =>
{
    int a = today.Year - x.DateOfBirth.Year;
    if (x.DateOfBirth.AddYears(a) > today) a--;
    return a < MinAge || a > MaxAge;
});
Console.WriteLine($"Nguoi sai do tuoi ({MinAge}-{MaxAge})        : {underAge}   {(underAge == 0 ? "DAT" : "LOI")}");

int mismatch = donors
    .Where(x => x.LastDonationDate != null)
    .Count(x =>
    {
        var last = donations.Where(dn => dn.DonorId == x.Id)
                            .Select(dn => DateOnly.FromDateTime(dn.DonatedAt.DateTime))
                            .DefaultIfEmpty()
                            .Max();
        return last != x.LastDonationDate;
    });
Console.WriteLine($"LastDonationDate khong khop Donations : {mismatch}   {(mismatch == 0 ? "DAT" : "LOI")}");

int gapViolation = donations
    .GroupBy(dn => dn.DonorId)
    .Sum(g =>
    {
        var dates = g.Select(x => x.DonatedAt).OrderBy(x => x).ToList();
        int bad = 0;
        for (int i = 1; i < dates.Count; i++)
            if ((dates[i] - dates[i - 1]).TotalDays < MinGapDays) bad++;
        return bad;
    });
Console.WriteLine($"Vi pham gian cach {MinGapDays} ngay          : {gapViolation}   {(gapViolation == 0 ? "DAT" : "LOI")}");

// ---------------------------------------------------------------------
// 8. KIEM TRA TRUY VAN KHONG GIAN
// Xac nhan spatial index va kieu geography hoat dong dung
// ---------------------------------------------------------------------

Console.WriteLine();
Console.WriteLine("===== KIEM TRA TRUY VAN KHONG GIAN =====");

var testHospital = hospitals[0];
const double RadiusMeters = 15000;

var nearby = await db.Donors
    .Where(x => x.IsAvailable
             && x.HealthEligible
             && x.Location.Distance(testHospital.Location) <= RadiusMeters)
    .CountAsync();

Console.WriteLine($"Benh vien        : {testHospital.Name}");
Console.WriteLine($"Ban kinh         : {RadiusMeters / 1000} km");
Console.WriteLine($"Ung vien tim duoc: {nearby}");

var nearest = await db.Donors
    .OrderBy(x => x.Location.Distance(testHospital.Location))
    .Select(x => new
    {
        x.BloodGroup,
        x.RhFactor,
        x.AddressText,
        Meters = x.Location.Distance(testHospital.Location)
    })
    .Take(5)
    .ToListAsync();

Console.WriteLine();
Console.WriteLine("5 nguoi hien gan nhat:");
foreach (var n in nearest)
{
    string sign = n.RhFactor == RhFactor.Positive ? "+" : "-";
    Console.WriteLine($"  {n.BloodGroup,-2}{sign}  {n.Meters,8:F0} m  {n.AddressText}");
}

Console.WriteLine();
Console.WriteLine("Seed hoan tat.");

// =====================================================================
// HAM HO TRO
// =====================================================================

static double[] BuildCdf(double[] weights)
{
    var cdf = new double[weights.Length];
    double sum = 0;
    for (int i = 0; i < weights.Length; i++)
    {
        sum += weights[i];
        cdf[i] = sum;
    }
    for (int i = 0; i < cdf.Length; i++) cdf[i] /= sum;
    return cdf;
}

static int PickIndex(double[] cdf, Random rng)
{
    double u = rng.NextDouble();
    for (int i = 0; i < cdf.Length; i++)
        if (u <= cdf[i]) return i;
    return cdf.Length - 1;
}

static double NextGaussian(Random rng, double mean, double stdDev)
{
    double u1 = 1.0 - rng.NextDouble();
    double u2 = 1.0 - rng.NextDouble();
    double z = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
    return mean + stdDev * z;
}