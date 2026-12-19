using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Tests.Routing;

// =====================================================================
// Muc 6.6 qua DispatchService: thoi gian di chuyen tu ITravelTimeProvider
// phai di vao bo giai, vao loi goi da luu va vao ket qua tra ve.
// =====================================================================

/// <summary>Nguon thoi gian gia: ghi lai cac lan goi, tra so phut cho truoc.</summary>
internal sealed class StubTravel : ITravelTimeProvider
{
    public List<(GeoPoint Origin, IReadOnlyList<TravelLeg> Legs, DateTimeOffset At)> Calls { get; } = new();
    public Dictionary<Guid, int> Minutes { get; } = new();
    public int DefaultMinutes { get; set; } = 10;
    public HashSet<Guid>? Road { get; set; }
    public double Rush { get; set; } = 1.0;

    public Task<TravelEstimate> EstimateAsync(
        GeoPoint origin, IReadOnlyList<TravelLeg> legs, DateTimeOffset at, CancellationToken ct = default)
    {
        Calls.Add((origin, legs, at));
        var m = legs.ToDictionary(l => l.Id, l => Minutes.GetValueOrDefault(l.Id, DefaultMinutes));
        var road = Road ?? legs.Where(l => l.Route).Select(l => l.Id).ToHashSet();
        return Task.FromResult(new TravelEstimate(m, road, true, Rush));
    }
}

public class DispatchTravelTests
{
    [Fact]
    public async Task Thoi_gian_tu_nguon_di_vao_loi_goi_va_ket_qua()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        // Thoi gian dai lam giam xac suat den (p *= e^(-t/60)) nen can du nguoi
        var donors = TestDb.AddDonors(db, 10);
        await db.SaveChangesAsync();

        var travel = new StubTravel { DefaultMinutes = 37, Rush = 1.5 };
        var res = await Services.Dispatch(db, new RecordingNotifier(), travel: travel).DispatchAsync(r.Id);

        Assert.True(res.IsFeasible, res.Message);
        var call = Assert.Single(travel.Calls);
        // Goc la benh vien (vi do, kinh do), gio la luc dieu phoi
        Assert.Equal(new GeoPoint(10.7570, 106.6600), call.Origin);
        Assert.True((DateTimeOffset.Now - call.At).Duration() < TimeSpan.FromMinutes(1));
        Assert.Equal(donors.Select(d => d.Id).ToHashSet(), call.Legs.Select(l => l.Id).ToHashSet());

        Assert.All(res.Selected, s => Assert.Equal(37, s.TravelTimeMinutes));
        var saved = await db.Calls.Where(c => c.CallRoundId == res.CallRoundId).ToListAsync();
        Assert.NotEmpty(saved);
        Assert.All(saved, c => Assert.Equal(37, c.TravelTimeMinutes));

        Assert.Equal(TravelTimeSource.Road, res.TravelTimeSource);
        Assert.Equal(1.5, res.RushHourFactor);
    }

    [Fact]
    public async Task Chi_nguoi_co_the_duoc_chon_moi_duoc_hoi_duong_that()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 1);           // O+ can mau toan phan
        var ok = TestDb.AddDonor(db);
        var otherGroup = TestDb.AddDonor(db, BloodGroup.A);           // A khong cho duoc O
        var busyOff = TestDb.AddDonor(db); busyOff.IsAvailable = false;
        var unwell = TestDb.AddDonor(db); unwell.HealthEligible = false;
        var deferred = TestDb.AddDonor(db); deferred.DeferredUntil = DateTimeOffset.Now.AddDays(3);
        var deferEnded = TestDb.AddDonor(db); deferEnded.DeferredUntil = DateTimeOffset.Now.AddDays(-1);
        var oNeg = TestDb.AddDonor(db, BloodGroup.O, RhFactor.Negative);  // O- cho duoc O+
        await db.SaveChangesAsync();

        var travel = new StubTravel();
        await Services.Dispatch(db, new RecordingNotifier(), travel: travel).DispatchAsync(r.Id);

        var legs = Assert.Single(travel.Calls).Legs.ToDictionary(l => l.Id);
        Assert.True(legs[ok.Id].Route);
        Assert.True(legs[deferEnded.Id].Route);
        Assert.True(legs[oNeg.Id].Route);
        Assert.False(legs[otherGroup.Id].Route);
        Assert.False(legs[busyOff.Id].Route);
        Assert.False(legs[unwell.Id].Route);
        Assert.False(legs[deferred.Id].Route);

        // Toa do nguoi hien (vi do, kinh do) va khoang cach duong chim bay duoc chuyen dung
        Assert.Equal(10.7570, legs[ok.Id].To.Lat, 6);
        Assert.Equal(106.6650, legs[ok.Id].To.Lng, 6);
        Assert.True(legs[ok.Id].StraightMeters > 0);
    }

    [Fact]
    public async Task Nguoi_da_goi_hoac_dang_ban_khong_nam_trong_danh_sach_hoi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        var other = TestDb.AddRequest(db, TestDb.AddHospital(db, "Benh vien khac"));
        var calledHere = TestDb.AddDonor(db);
        TestDb.AddCall(db, r, calledHere, CallResponseStatus.Declined);
        var busyThere = TestDb.AddDonor(db);
        TestDb.AddCall(db, other, busyThere, CallResponseStatus.Accepted);
        var free = TestDb.AddDonor(db);
        await db.SaveChangesAsync();

        var travel = new StubTravel();
        await Services.Dispatch(db, new RecordingNotifier(), travel: travel).DispatchAsync(r.Id);

        var ids = Assert.Single(travel.Calls).Legs.Select(l => l.Id).ToList();
        Assert.Equal(new[] { free.Id }, ids);
    }

    [Fact]
    public async Task Duong_that_dai_lam_nguoi_gan_khong_kip_han_chot()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);                        // han chot sau 3 gio
        var nearButRiver = TestDb.AddDonor(db, lngOffset: 0.001);
        var farther = TestDb.AddDonor(db, lngOffset: 0.02);
        TestDb.AddDonors(db, 8);
        await db.SaveChangesAsync();

        // Duong chim bay: ca hai deu kip. Duong that: nguoi gan phai vong 5 gio.
        var travel = new StubTravel { DefaultMinutes = 15 };
        travel.Minutes[nearButRiver.Id] = 300;
        // Ghim ca hai: nguoi gan van bi loai vi rang buoc cung C3 (khong kip han chot)
        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(nearButRiver.Id, farther.Id), travel)
            .DispatchAsync(r.Id);

        Assert.True(res.IsFeasible, res.Message);
        Assert.DoesNotContain(res.Selected, s => s.DonorId == nearButRiver.Id);
        Assert.Contains(res.Selected, s => s.DonorId == farther.Id);
    }

    [Fact]
    public async Task Ket_qua_noi_ro_lan_ca_duong_that_va_uoc_tinh()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 2);
        var a = TestDb.AddDonor(db, lngOffset: 0.001);
        var b = TestDb.AddDonor(db, lngOffset: 0.002);
        TestDb.AddDonors(db, 10);
        await db.SaveChangesAsync();

        var travel = new StubTravel { Road = new HashSet<Guid> { a.Id } };
        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(a.Id, b.Id), travel)
            .DispatchAsync(r.Id);

        Assert.True(res.IsFeasible, res.Message);
        Assert.Contains(res.Selected, s => s.DonorId == a.Id);
        Assert.Contains(res.Selected, s => s.DonorId == b.Id);
        Assert.Equal(TravelTimeSource.Mixed, res.TravelTimeSource);
    }

    [Fact]
    public async Task Khong_kha_thi_van_noi_nguon_thoi_gian_cua_nguoi_da_xet()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        TestDb.AddDonor(db);
        await db.SaveChangesAsync();

        // Ai cung mat 10 tieng: khong ai kip
        var travel = new StubTravel { DefaultMinutes = 600, Rush = 1.4 };
        var res = await Services.Dispatch(db, new RecordingNotifier(), travel: travel).DispatchAsync(r.Id);

        Assert.False(res.IsFeasible);
        Assert.Contains(res.ExclusionBreakdown, e => e.Reason == "CannotArriveInTime");
        Assert.Equal(TravelTimeSource.Road, res.TravelTimeSource);
        Assert.Equal(1.4, res.RushHourFactor);
    }

    [Fact]
    public async Task Khong_truyen_nguon_thi_giu_cong_thuc_cu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        TestDb.AddDonors(db, 3);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.True(res.IsFeasible, res.Message);
        Assert.Equal(TravelTimeSource.StraightLine, res.TravelTimeSource);
        Assert.Equal(1.0, res.RushHourFactor);
        var saved = await db.Calls.Where(c => c.CallRoundId == res.CallRoundId).ToListAsync();
        Assert.All(saved, c => Assert.Equal(StraightLineTravel.Minutes(c.DistanceMeters), c.TravelTimeMinutes));
    }

    [Fact]
    public void Hop_dong_JSON_tra_nguon_bang_chu()
    {
        var dto = new Api.Dtos.DispatchResponseDto { TravelTimeSource = TravelTimeSource.Mixed, RushHourFactor = 1.5 };
        var opts = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        opts.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        string json = System.Text.Json.JsonSerializer.Serialize(dto, opts);
        Assert.Contains("\"travelTimeSource\":\"Mixed\"", json);
        Assert.Contains("\"rushHourFactor\":1.5", json);

        // Mac dinh cho cac nhanh tra som (kho du mau...)
        var empty = new Api.Dtos.DispatchResponseDto();
        Assert.Equal(TravelTimeSource.StraightLine, empty.TravelTimeSource);
        Assert.Equal(1.0, empty.RushHourFactor);
    }
}
