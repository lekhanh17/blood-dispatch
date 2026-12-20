using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NetTopologySuite.Geometries;

namespace BloodDispatch.Tests.TestSupport;

// =====================================================================
// CSDL TRONG BO NHO CHO KIEM THU
//
// Dung EF Core InMemory thay SQL Server: chay duoc tren moi may, khong can
// cai dat gi. Gioi han can nho khi doc ket qua:
//   - Khong kiem duoc rang buoc rieng cua SQL Server (unique index co
//     loc, kieu geography). Phan do kiem bang cach doc cau SQL ma
//     "dotnet ef migrations script" sinh ra.
//   - Distance() cua NetTopologySuite tinh tren mat phang (don vi do),
//     khong phai met. Moi diem trong kiem thu dat rat gan nhau nen luon
//     nam trong ban kinh tim kiem.
//   - Giao dich bi bo qua (canh bao TransactionIgnoredWarning da tat).
// Moi lan goi Create() la mot CSDL rieng, cac test khong dung cham nhau.
// =====================================================================

internal static class TestDb
{
    private static readonly GeometryFactory Geo = new(new PrecisionModel(), 4326);

    public static AppDbContext Create() => Create("bd-test-" + Guid.NewGuid());

    /// <summary>
    /// Mo them mot DbContext tren CUNG CSDL bo nho (cung ten), de mo phong
    /// hai request chay song song tren cung du lieu.
    /// </summary>
    public static AppDbContext Create(string databaseName, params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));

        if (interceptors.Length > 0) builder.AddInterceptors(interceptors);

        return new AppDbContext(builder.Options);
    }

    /// <summary>Them nhieu nguoi hien du dieu kien, cach nhau mot chut.</summary>
    public static List<Donor> AddDonors(
        AppDbContext db, int count, double startOffset = 0.010,
        BloodGroup group = BloodGroup.O, RhFactor rh = RhFactor.Positive)
        => Enumerable.Range(0, count)
            .Select(i => AddDonor(db, group, rh, startOffset + i * 0.001))
            .ToList();

    /// <summary>Diem (kinh do, vi do) quanh trung tam TP.HCM.</summary>
    public static Point At(double lng, double lat) => Geo.CreatePoint(new Coordinate(lng, lat));

    public static Hospital AddHospital(AppDbContext db, string name = "Benh vien Thu nghiem")
    {
        var h = new Hospital
        {
            Id = Guid.NewGuid(),
            Name = name,
            AddressText = "1 Duong Thu nghiem",
            Phone = "02800000000",
            Location = At(106.6600, 10.7570)
        };
        db.Hospitals.Add(h);
        return h;
    }

    /// <summary>
    /// Nguoi hien du dieu kien mac dinh: 30 tuoi, 60 kg, chua hien lan
    /// nao, dang san sang, o rat gan benh vien.
    /// </summary>
    public static Donor AddDonor(
        AppDbContext db,
        BloodGroup group = BloodGroup.O,
        RhFactor rh = RhFactor.Positive,
        double lngOffset = 0.005)
    {
        var d = new Donor
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            BloodGroup = group,
            RhFactor = rh,
            DateOfBirth = DateOnly.FromDateTime(DateTime.Today.AddYears(-30)),
            Gender = Gender.Male,
            WeightKg = 60,
            Location = At(106.6600 + lngOffset, 10.7570),
            AddressText = "Nha thu nghiem",
            IsAvailable = true,
            HealthEligible = true,
            CreatedAt = DateTimeOffset.Now,
            UpdatedAt = DateTimeOffset.Now
        };
        db.Donors.Add(d);
        return d;
    }

    public static BloodRequest AddRequest(
        AppDbContext db,
        Hospital hospital,
        int unitsNeeded = 1,
        BloodGroup group = BloodGroup.O,
        RhFactor rh = RhFactor.Positive,
        RequestStatus status = RequestStatus.Open)
    {
        var r = new BloodRequest
        {
            Id = Guid.NewGuid(),
            HospitalId = hospital.Id,
            Hospital = hospital,
            BloodGroup = group,
            RhFactor = rh,
            UnitsNeeded = unitsNeeded,
            Deadline = DateTimeOffset.Now.AddHours(3),
            Priority = RequestPriority.Urgent,
            Status = status,
            CreatedAt = DateTimeOffset.Now
        };
        db.BloodRequests.Add(r);
        return r;
    }

    /// <summary>Them mot lo vao kho (muc 6.4). expiry null = lo cu khong ro han.</summary>
    public static BloodInventory AddLot(
        AppDbContext db, Hospital hospital, int units,
        BloodComponent component = BloodComponent.WholeBlood,
        DateOnly? expiry = null,
        BloodGroup group = BloodGroup.O,
        RhFactor rh = RhFactor.Positive)
    {
        var lot = new BloodInventory
        {
            Id = Guid.NewGuid(),
            HospitalId = hospital.Id,
            BloodGroup = group,
            RhFactor = rh,
            Component = component,
            ExpiryDate = expiry,
            UnitsAvailable = units,
            UpdatedAt = DateTimeOffset.Now.AddDays(-1)
        };
        db.BloodInventories.Add(lot);
        return lot;
    }

    /// <summary>Hom nay cong them [days] ngay.</summary>
    public static DateOnly Day(int days) => DateOnly.FromDateTime(DateTime.Today).AddDays(days);

    /// <summary>Them mot dot goi kem mot loi goi cho nguoi hien voi trang thai cho truoc.</summary>
    public static Call AddCall(
        AppDbContext db,
        BloodRequest request,
        Donor donor,
        CallResponseStatus status,
        int roundNumber = 1)
    {
        var round = db.CallRounds.Local.FirstOrDefault(
                        r => r.BloodRequestId == request.Id && r.RoundNumber == roundNumber)
                    ?? db.CallRounds.Add(new CallRound
                    {
                        Id = Guid.NewGuid(),
                        BloodRequestId = request.Id,
                        BloodRequest = request,
                        RoundNumber = roundNumber,
                        EscalationLevel = 1,
                        CreatedAt = DateTimeOffset.Now
                    }).Entity;

        var call = new Call
        {
            Id = Guid.NewGuid(),
            CallRoundId = round.Id,
            CallRound = round,
            DonorId = donor.Id,
            SentAt = DateTimeOffset.Now.AddMinutes(-10),
            ExpiresAt = DateTimeOffset.Now.AddMinutes(35),
            Channel = NotificationChannel.Fcm,
            Score = 1.5m,
            PredictedProbability = 0.5m,
            TravelTimeMinutes = 12,
            DistanceMeters = 3000,
            WeeksSinceLastDonation = -1,
            ResponseStatus = status,
            RespondedAt = status == CallResponseStatus.Pending ? null : DateTimeOffset.Now.AddMinutes(-5)
        };
        db.Calls.Add(call);
        return call;
    }
}
