using System.Security.Claims;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BloodDispatch.Tests.BloodTest;

// =====================================================================
// Tinh nang B - nhom mau da xac minh.
//   1. Bo giai: g_i (tu khai < 1, da xac minh = 1), mac dinh tat.
//   2. Ghi ket qua xet nghiem cua mot lan hien: xac minh, sua nhom, tru
//      don vi khong dung duoc, mo lai yeu cau.
//   3. Man hinh: danh dau da xac minh, ho so nguoi hien.
// =====================================================================

public class GroupConfidenceSolverTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.FromHours(7));

    private static BloodRequestInput Request(int units = 2) => new()
    {
        RequestId = Guid.NewGuid(),
        HospitalName = "BV thu nghiem",
        BloodGroup = BloodGroup.O,
        RhFactor = RhFactor.Positive,
        UnitsNeeded = units,
        Deadline = Now.AddHours(3),
        Priority = RequestPriority.Urgent
    };

    private static List<DonorCandidate> Pool(int count, Func<int, double>? g = null) =>
        Enumerable.Range(0, count).Select(i => new DonorCandidate
        {
            DonorId = new Guid(i + 1, 0, 0, new byte[8]),
            DisplayName = $"ND-{i}",
            BloodGroup = BloodGroup.O,
            RhFactor = RhFactor.Positive,
            DistanceMeters = 800 + i * 350,
            TravelTimeMinutes = 3 + i,
            WeeksSinceLastDonation = i % 3 == 0 ? int.MaxValue : 20 + i,
            RecentCallCount = i % 2,
            IsAvailable = true,
            HealthEligible = true,
            Age = 25 + i % 20,
            WeightKg = 55 + i % 15,
            BloodGroupConfidence = g?.Invoke(i) ?? 1.0
        }).ToList();

    private static DispatchResult Solve(IReadOnlyList<DonorCandidate> pool, int units = 2)
    {
        var request = Request(units);
        return new DispatchSolver(deterministic: true)
            .Solve(request, pool, SolverOptions.ForPriority(request.Priority), Now);
    }

    [Fact]
    public void Mac_dinh_g_bang_1_ket_qua_giong_het_truoc()
    {
        var a = Solve(Pool(30));
        var b = Solve(Pool(30, _ => 1.0));

        Assert.Equal(a.Selected.Select(s => s.Donor.DonorId), b.Selected.Select(s => s.Donor.DonorId));
        Assert.Equal(a.ExpectedUnits, b.ExpectedUnits);
        Assert.All(a.Selected, s => Assert.DoesNotContain("tự khai", s.Explain()));
    }

    [Fact]
    public void Nguoi_chua_xac_minh_tinh_ky_vong_thap_hon_nen_goi_them()
    {
        var verified = Solve(Pool(40));
        var selfReported = Solve(Pool(40, _ => 0.7));

        Assert.True(selfReported.IsFeasible);
        Assert.True(selfReported.Selected.Count > verified.Selected.Count,
            $"g=0,7 phai goi nhieu hon: {selfReported.Selected.Count} so voi {verified.Selected.Count}");
        Assert.Equal(selfReported.Selected.Sum(s => s.Probability * 0.7), selfReported.ExpectedUnits, 9);
        Assert.All(selfReported.Selected, s => Assert.Contains("tự khai", s.Explain()));
    }

    [Fact]
    public void G_nhan_chung_voi_q()
    {
        var pool = Pool(1);
        var d = pool[0];
        var both = new DonorCandidate
        {
            DonorId = d.DonorId, DisplayName = d.DisplayName, BloodGroup = d.BloodGroup, RhFactor = d.RhFactor,
            DistanceMeters = d.DistanceMeters, TravelTimeMinutes = d.TravelTimeMinutes,
            WeeksSinceLastDonation = d.WeeksSinceLastDonation, RecentCallCount = 0, IsAvailable = true, HealthEligible = true,
            Age = d.Age, WeightKg = d.WeightKg, ScreeningPassProbability = 0.8, BloodGroupConfidence = 0.9
        };
        var scored = CandidateScorer.Score(both, Request(), SolverOptions.ForPriority(RequestPriority.Urgent), 0.5);
        Assert.Equal(0.5 * 0.8 * 0.9, scored.ExpectedYield, 12);
    }

    /// <summary>Nguoi hien giong het nhau (cung chi phi, cung p), chi khac g.</summary>
    private static List<DonorCandidate> Identical(int verified, int selfReported, double g) =>
        Enumerable.Range(0, verified + selfReported).Select(i => new DonorCandidate
        {
            DonorId = new Guid(i + 1, 0, 0, new byte[8]),
            DisplayName = $"ND-{i}",
            BloodGroup = BloodGroup.O,
            RhFactor = RhFactor.Positive,
            DistanceMeters = 1500,
            TravelTimeMinutes = 6,
            WeeksSinceLastDonation = 30,
            RecentCallCount = 0,
            IsAvailable = true,
            HealthEligible = true,
            Age = 30,
            WeightKg = 60,
            BloodGroupConfidence = i < verified ? 1.0 : g
        }).ToList();

    [Fact]
    public void Co_nguoi_da_xac_minh_thi_lam_phien_it_nguoi_hon()
    {
        var mixed = Solve(Identical(10, 10, 0.5), units: 1);
        var allSelfReported = Solve(Identical(0, 20, 0.5), units: 1);

        Assert.True(mixed.IsFeasible);
        Assert.True(allSelfReported.IsFeasible);

        // Cung chi phi moi nguoi: bo giai chon it nguoi nhat co the, nen
        // dung nguoi da xac minh (dong gop gap doi) truoc.
        double p = mixed.Selected[0].Probability;
        int minimal = (int)Math.Ceiling(mixed.RequiredExpectedUnits / p - 1e-9);
        Assert.Equal(minimal, mixed.Selected.Count);
        Assert.True(mixed.Selected.Count < allSelfReported.Selected.Count,
            $"{mixed.Selected.Count} nguoi (co xac minh) phai it hon {allSelfReported.Selected.Count} (toan tu khai)");
        Assert.Contains(mixed.Selected, s => s.Donor.BloodGroupConfidence == 1.0);
        Assert.True(mixed.ExpectedUnits >= mixed.RequiredExpectedUnits - 1e-6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.1)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void Ti_le_khong_hop_le_bi_chan_luc_khoi_dong(double rate)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new GroupConfidenceModel(rate));

    [Fact]
    public void Cau_hinh()
    {
        Assert.Null(SolverTuning.Default.GroupConfidence);
        Assert.Equal(1.0, SolverTuning.Default.GroupConfidenceFor(false));
        var t = SolverTuning.Default with { GroupConfidence = new GroupConfidenceModel(0.9) };
        Assert.Equal(0.9, t.GroupConfidenceFor(false));
        Assert.Equal(1.0, t.GroupConfidenceFor(true));
        Assert.Equal(1.0, new GroupConfidenceModel(1.0).For(false));
    }

    // ---------------------------------------------------------------
    // Qua DispatchService
    // ---------------------------------------------------------------

    [Fact]
    public async Task Dieu_phoi_truyen_trang_thai_xac_minh_xuong_bo_giai_va_man_de_xuat()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donors = TestDb.AddDonors(db, 10);
        foreach (var d in donors.Take(5)) d.BloodGroupVerifiedAt = DateTimeOffset.Now.AddDays(-30);
        var r = TestDb.AddRequest(db, h);
        await db.SaveChangesAsync();
        var verifiedIds = donors.Take(5).Select(d => d.Id).ToHashSet();

        var tuning = SolverTuning.Default with { GroupConfidence = new GroupConfidenceModel(0.5) };
        var res = await Services.Dispatch(db, new RecordingNotifier(), tuning).DispatchAsync(r.Id);

        Assert.True(res.IsFeasible);
        Assert.NotEmpty(res.Selected);
        foreach (var s in res.Selected)
        {
            Assert.Equal(verifiedIds.Contains(s.DonorId), s.BloodGroupVerified);
            Assert.Equal(!verifiedIds.Contains(s.DonorId), s.Reason.Contains("tự khai"));
        }
        double expected = res.Selected.Sum(s => s.PredictedProbability * (s.BloodGroupVerified ? 1.0 : 0.5));
        Assert.Equal(Math.Round(expected, 2), res.ExpectedUnits, 1);
    }

    [Fact]
    public async Task Dieu_phoi_mac_dinh_khong_tinh_g()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        TestDb.AddDonors(db, 10);
        var r = TestDb.AddRequest(db, h);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.True(res.IsFeasible);
        Assert.All(res.Selected, s => Assert.DoesNotContain("tự khai", s.Reason));
        Assert.All(res.Selected, s => Assert.False(s.BloodGroupVerified));
    }
}

public class BloodTestServiceTests
{
    /// <summary>Mot yeu cau O+ (mau toan phan), mot nguoi hien khai O+ da hien cho yeu cau do.</summary>
    private static (Hospital H, BloodRequest R, Donor D, Donation Don, Call C) Seed(
        AppDbContext db, int unitsNeeded = 2, int unitsFulfilled = 1,
        RequestStatus status = RequestStatus.Open, int deadlineHours = 3)
    {
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: unitsNeeded, status: status);
        r.UnitsFulfilled = unitsFulfilled;
        r.Deadline = DateTimeOffset.Now.AddHours(deadlineHours);
        if (status != RequestStatus.Open) r.ClosedAt = DateTimeOffset.Now.AddMinutes(-5);
        var d = TestDb.AddDonor(db);           // khai O+
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Donated);
        var don = new Donation
        {
            Id = Guid.NewGuid(), DonorId = d.Id, HospitalId = h.Id, BloodRequestId = r.Id,
            DonatedAt = DateTimeOffset.Now.AddMinutes(-30), VolumeMl = 350
        };
        db.Donations.Add(don);
        return (h, r, d, don, c);
    }

    [Fact]
    public async Task Khop_khai_bao_thi_xac_minh_va_khong_doi_yeu_cau()
    {
        using var db = TestDb.Create();
        var (h, r, d, don, _) = Seed(db);
        await db.SaveChangesAsync();
        var me = Guid.NewGuid();

        var res = await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.O, RhFactor.Positive, h.Id, me);

        Assert.True(res.Matched);
        Assert.False(res.ExcludedFromRequest);
        Assert.Equal("O+", res.TestedBloodGroupText);
        Assert.Equal("O+", res.DeclaredBloodGroupText);

        var donor = await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id);
        Assert.NotNull(donor.BloodGroupVerifiedAt);
        Assert.Equal(h.Id, donor.BloodGroupVerifiedHospitalId);

        var saved = await db.Donations.AsNoTracking().SingleAsync(x => x.Id == don.Id);
        Assert.Equal(BloodGroup.O, saved.TestedBloodGroup);
        Assert.Equal(RhFactor.Positive, saved.TestedRhFactor);
        Assert.Equal(BloodGroup.O, saved.DeclaredBloodGroup);
        Assert.Equal(me, saved.TestedByUserId);
        Assert.NotNull(saved.TestedAt);

        var req = await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(1, req.UnitsFulfilled);
        Assert.Equal(RequestStatus.Open, req.Status);
    }

    [Fact]
    public async Task Khac_khai_bao_nhung_van_truyen_duoc_thi_sua_ho_so_giu_don_vi()
    {
        using var db = TestDb.Create();
        var (h, r, d, don, _) = Seed(db);
        await db.SaveChangesAsync();

        // O- truyen duoc cho benh nhan O+
        var res = await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.O, RhFactor.Negative, h.Id, null);

        Assert.False(res.Matched);
        Assert.False(res.ExcludedFromRequest);
        Assert.Contains("khác với khai báo O+", res.Message);

        var donor = await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id);
        Assert.Equal(RhFactor.Negative, donor.RhFactor);
        Assert.Equal(1, (await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id)).UnitsFulfilled);
    }

    [Fact]
    public async Task Sai_nhom_khong_truyen_duoc_thi_tru_don_vi_yeu_cau_van_mo()
    {
        using var db = TestDb.Create();
        var (h, r, d, don, _) = Seed(db, unitsNeeded: 3, unitsFulfilled: 2);
        await db.SaveChangesAsync();

        var res = await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.A, RhFactor.Positive, h.Id, null);

        Assert.True(res.ExcludedFromRequest);
        Assert.False(res.RequestReopened);
        Assert.Equal(1, res.UnitsFulfilled);
        Assert.Contains("không dùng được cho yêu cầu O+", res.Message);

        var donor = await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id);
        Assert.Equal(BloodGroup.A, donor.BloodGroup);
        var req = await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(1, req.UnitsFulfilled);
        Assert.Equal(RequestStatus.Open, req.Status);
        Assert.True((await db.Donations.AsNoTracking().SingleAsync(x => x.Id == don.Id)).ExcludedFromRequest);
    }

    [Fact]
    public async Task Yeu_cau_da_dong_vi_du_mau_con_han_thi_mo_lai()
    {
        using var db = TestDb.Create();
        var (h, r, _, don, _) = Seed(db, unitsNeeded: 2, unitsFulfilled: 2, status: RequestStatus.Fulfilled);
        await db.SaveChangesAsync();

        var res = await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.B, RhFactor.Positive, h.Id, null);

        Assert.True(res.RequestReopened);
        Assert.Equal("Open", res.RequestStatus);
        Assert.Contains("mở lại yêu cầu", res.Message);
        var req = await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(RequestStatus.Open, req.Status);
        Assert.Null(req.ClosedAt);
        Assert.Equal(1, req.UnitsFulfilled);
    }

    [Fact]
    public async Task Yeu_cau_da_dong_ma_qua_han_thi_chuyen_that_bai()
    {
        using var db = TestDb.Create();
        var (h, r, _, don, _) = Seed(db, unitsNeeded: 1, unitsFulfilled: 1,
            status: RequestStatus.Fulfilled, deadlineHours: -1);
        await db.SaveChangesAsync();

        var res = await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.AB, RhFactor.Positive, h.Id, null);

        Assert.False(res.RequestReopened);
        var req = await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(RequestStatus.Failed, req.Status);
        Assert.NotNull(req.ClosedAt);
        Assert.Equal(0, req.UnitsFulfilled);
    }

    [Fact]
    public async Task Yeu_cau_da_huy_thi_chi_tru_so_khong_mo_lai()
    {
        using var db = TestDb.Create();
        var (h, r, _, don, _) = Seed(db, unitsNeeded: 2, unitsFulfilled: 1, status: RequestStatus.Cancelled);
        await db.SaveChangesAsync();

        await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.A, RhFactor.Negative, h.Id, null);

        var req = await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(RequestStatus.Cancelled, req.Status);
        Assert.Equal(0, req.UnitsFulfilled);
    }

    [Fact]
    public async Task So_don_vi_khong_bao_gio_am()
    {
        using var db = TestDb.Create();
        var (h, r, _, don, _) = Seed(db, unitsFulfilled: 0);
        await db.SaveChangesAsync();

        await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.A, RhFactor.Positive, h.Id, null);
        Assert.Equal(0, (await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id)).UnitsFulfilled);
    }

    [Fact]
    public async Task Ghi_lan_hai_thi_bi_chan_khong_tru_hai_lan()
    {
        using var db = TestDb.Create();
        var (h, r, _, don, _) = Seed(db, unitsNeeded: 3, unitsFulfilled: 2);
        await db.SaveChangesAsync();
        var svc = new BloodTestService(db);

        await svc.RecordAsync(don.Id, BloodGroup.A, RhFactor.Positive, h.Id, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.RecordAsync(don.Id, BloodGroup.A, RhFactor.Positive, h.Id, null));

        Assert.Equal(1, (await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id)).UnitsFulfilled);
    }

    [Fact]
    public async Task Lan_hien_cua_benh_vien_khac_thi_khong_thay_quan_tri_thi_duoc()
    {
        using var db = TestDb.Create();
        var (h, _, d, don, _) = Seed(db);
        var other = TestDb.AddHospital(db, "Benh vien khac");
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new BloodTestService(db).RecordAsync(don.Id, BloodGroup.O, RhFactor.Positive, other.Id, null));
        Assert.Null((await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).BloodGroupVerifiedAt);

        await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.O, RhFactor.Positive, null, null);
        Assert.NotNull((await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).BloodGroupVerifiedAt);
    }

    [Fact]
    public async Task Nhom_mau_khong_hop_le_va_lan_hien_khong_ton_tai()
    {
        using var db = TestDb.Create();
        var (h, _, _, don, _) = Seed(db);
        await db.SaveChangesAsync();
        var svc = new BloodTestService(db);

        await Assert.ThrowsAsync<ArgumentException>(() => svc.RecordAsync(don.Id, (BloodGroup)0, RhFactor.Positive, h.Id, null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.RecordAsync(don.Id, BloodGroup.O, (RhFactor)9, h.Id, null));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.RecordAsync(Guid.NewGuid(), BloodGroup.O, RhFactor.Positive, h.Id, null));
    }

    [Fact]
    public async Task Lan_hien_khong_gan_yeu_cau_chi_xac_minh()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        var don = new Donation { Id = Guid.NewGuid(), DonorId = d.Id, HospitalId = h.Id, DonatedAt = DateTimeOffset.Now, VolumeMl = 350 };
        db.Donations.Add(don);
        await db.SaveChangesAsync();

        var res = await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.B, RhFactor.Negative, h.Id, null);

        Assert.False(res.ExcludedFromRequest);
        Assert.Null(res.RequestStatus);
        Assert.Equal(BloodGroup.B, (await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).BloodGroup);
    }

    private sealed class TestedElsewhereJustBeforeSave(string db, Guid donationId) : SaveChangesInterceptor
    {
        private bool _fired;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (!_fired)
            {
                _fired = true;
                using var other = TestDb.Create(db);
                await new BloodTestService(other).RecordAsync(donationId, BloodGroup.A, RhFactor.Positive, null, null, ct);
            }
            return result;
        }
    }

    [Fact]
    public async Task Hai_may_ghi_cung_luc_thi_may_sau_409_va_chi_tru_mot_lan()
    {
        var name = "bd-bloodtest-race-" + Guid.NewGuid();
        Guid donationId, requestId, hospitalId;
        using (var seed = TestDb.Create(name))
        {
            var (h, r, _, don, _) = Seed(seed, unitsNeeded: 3, unitsFulfilled: 2);
            await seed.SaveChangesAsync();
            (donationId, requestId, hospitalId) = (don.Id, r.Id, h.Id);
        }

        using (var db = TestDb.Create(name, new TestedElsewhereJustBeforeSave(name, donationId)))
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new BloodTestService(db).RecordAsync(donationId, BloodGroup.A, RhFactor.Positive, hospitalId, null));
            Assert.Contains("vừa được ghi", ex.Message);
        }

        using var check = TestDb.Create(name);
        Assert.Equal(1, (await check.BloodRequests.SingleAsync(x => x.Id == requestId)).UnitsFulfilled);
    }
}

public class BloodTestApiTests
{
    private static ControllerContext As(params Claim[] claims) => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
    };

    private static ControllerContext Dispatcher(Guid hospitalId, Guid? userId = null) => As(
        new Claim(ClaimTypes.NameIdentifier, (userId ?? Guid.NewGuid()).ToString()),
        new Claim(ClaimTypes.Role, "Dispatcher"),
        new Claim("hospitalId", hospitalId.ToString()));

    private static (Hospital H, BloodRequest R, Donor D, Donation Don, Call C) Seed(AppDbContext db)
    {
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 2);
        r.UnitsFulfilled = 1;
        var d = TestDb.AddDonor(db);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Donated);
        var don = new Donation
        {
            Id = Guid.NewGuid(), DonorId = d.Id, HospitalId = h.Id, BloodRequestId = r.Id,
            DonatedAt = DateTimeOffset.Now.AddMinutes(-20), VolumeMl = 350
        };
        db.Donations.Add(don);
        return (h, r, d, don, c);
    }

    private static DonationsController Api(AppDbContext db, ControllerContext ctx) =>
        new(new BloodTestService(db)) { ControllerContext = ctx };

    [Fact]
    public async Task Dieu_phoi_vien_benh_vien_noi_hien_ghi_duoc_lan_hai_409()
    {
        using var db = TestDb.Create();
        var (h, _, _, don, _) = Seed(db);
        await db.SaveChangesAsync();
        var me = Guid.NewGuid();
        var api = Api(db, Dispatcher(h.Id, me));

        var ok = await api.RecordBloodTest(don.Id, new BloodTestDto { BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive }, default);
        var dto = Assert.IsType<BloodTestResultDto>(Assert.IsType<OkObjectResult>(ok.Result).Value);
        Assert.True(dto.Matched);
        Assert.Equal(me, (await db.Donations.AsNoTracking().SingleAsync(x => x.Id == don.Id)).TestedByUserId);

        var again = await api.RecordBloodTest(don.Id, new BloodTestDto { BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive }, default);
        Assert.IsType<ConflictObjectResult>(again.Result);
    }

    [Fact]
    public async Task Benh_vien_khac_hoac_chua_gan_benh_vien_thi_404()
    {
        using var db = TestDb.Create();
        var (_, _, d, don, _) = Seed(db);
        var other = TestDb.AddHospital(db, "Benh vien khac");
        await db.SaveChangesAsync();
        var body = new BloodTestDto { BloodGroup = BloodGroup.A, RhFactor = RhFactor.Positive };

        Assert.IsType<NotFoundObjectResult>((await Api(db, Dispatcher(other.Id)).RecordBloodTest(don.Id, body, default)).Result);
        Assert.IsType<NotFoundObjectResult>((await Api(db, As(
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, "Dispatcher"))).RecordBloodTest(don.Id, body, default)).Result);

        Assert.Null((await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).BloodGroupVerifiedAt);

        // Quan tri vien khong gan benh vien van ghi duoc
        var admin = As(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "Admin"));
        Assert.IsType<OkObjectResult>((await Api(db, admin).RecordBloodTest(don.Id, body, default)).Result);
    }

    [Fact]
    public async Task Quan_tri_vien_co_gan_benh_vien_khac_van_khong_bi_gioi_han()
    {
        using var db = TestDb.Create();
        var (_, _, _, don, _) = Seed(db);
        var other = TestDb.AddHospital(db, "Benh vien khac");
        await db.SaveChangesAsync();

        var admin = As(
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, "Admin"),
            new Claim("hospitalId", other.Id.ToString()));
        var res = await Api(db, admin).RecordBloodTest(don.Id,
            new BloodTestDto { BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive }, default);
        Assert.IsType<OkObjectResult>(res.Result);
    }

    [Fact]
    public async Task Nhom_mau_thieu_thi_400()
    {
        using var db = TestDb.Create();
        var (h, _, _, don, _) = Seed(db);
        await db.SaveChangesAsync();

        var res = await Api(db, Dispatcher(h.Id)).RecordBloodTest(don.Id, new BloodTestDto(), default);
        Assert.IsType<BadRequestObjectResult>(res.Result);
    }

    // ---------------------------------------------------------------
    // Man chi tiet yeu cau
    // ---------------------------------------------------------------

    [Fact]
    public async Task Man_chi_tiet_co_ma_lan_hien_ket_qua_va_danh_dau_xac_minh()
    {
        using var db = TestDb.Create();
        var (h, r, d, don, c) = Seed(db);
        var other = TestDb.AddDonor(db);
        other.BloodGroupVerifiedAt = DateTimeOffset.Now.AddDays(-60);
        var pending = TestDb.AddCall(db, r, other, CallResponseStatus.Pending);
        await db.SaveChangesAsync();

        var api = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier()))
        {
            ControllerContext = Dispatcher(h.Id)
        };

        async Task<Dictionary<Guid, CallDto>> Calls()
        {
            var res = await api.GetDetail(r.Id, default);
            var dto = Assert.IsType<RequestDetailDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
            return dto.Rounds.SelectMany(x => x.Calls).ToDictionary(x => x.Id);
        }

        var before = await Calls();
        Assert.Equal(don.Id, before[c.Id].DonationId);
        Assert.Null(before[c.Id].TestedBloodGroupText);
        Assert.False(before[c.Id].BloodGroupVerified);
        Assert.Null(before[pending.Id].DonationId);
        Assert.True(before[pending.Id].BloodGroupVerified);

        await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.A, RhFactor.Positive, h.Id, null);

        var after = await Calls();
        Assert.Equal("A+", after[c.Id].TestedBloodGroupText);
        Assert.True(after[c.Id].ExcludedFromRequest);
        Assert.True(after[c.Id].BloodGroupVerified);
        Assert.Equal("A+", after[c.Id].BloodGroupText);
    }

    // ---------------------------------------------------------------
    // Ho so nguoi hien
    // ---------------------------------------------------------------

    private static DonorsController DonorApi(AppDbContext db, Donor d) => new(db)
    {
        ControllerContext = As(new Claim(ClaimTypes.NameIdentifier, d.UserId.ToString()))
    };

    private static async Task<DonorProfileDto> Me(AppDbContext db, Donor d) =>
        Assert.IsType<DonorProfileDto>(Assert.IsType<OkObjectResult>((await DonorApi(db, d).GetMe(default)).Result).Value);

    [Fact]
    public async Task Ho_so_hien_noi_xac_minh_va_nhom_da_khai_khi_khac()
    {
        using var db = TestDb.Create();
        var (h, _, d, don, _) = Seed(db);
        await db.SaveChangesAsync();

        var me = await Me(db, d);
        Assert.False(me.BloodGroupVerified);
        Assert.Null(me.BloodGroupVerifiedHospitalName);
        Assert.Null(me.DeclaredBloodGroupText);

        await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.A, RhFactor.Positive, h.Id, null);

        me = await Me(db, d);
        Assert.True(me.BloodGroupVerified);
        Assert.NotNull(me.BloodGroupVerifiedAt);
        Assert.Equal(h.Name, me.BloodGroupVerifiedHospitalName);
        Assert.Equal("A+", me.BloodGroupText);
        Assert.Equal("O+", me.DeclaredBloodGroupText);
    }

    [Fact]
    public async Task Ho_so_khop_khai_bao_thi_khong_hien_nhom_da_khai()
    {
        using var db = TestDb.Create();
        var (h, _, d, don, _) = Seed(db);
        await db.SaveChangesAsync();

        await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.O, RhFactor.Positive, h.Id, null);

        var me = await Me(db, d);
        Assert.True(me.BloodGroupVerified);
        Assert.Null(me.DeclaredBloodGroupText);
    }
}
