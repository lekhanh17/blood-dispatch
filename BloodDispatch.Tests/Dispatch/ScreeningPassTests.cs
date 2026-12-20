using BloodDispatch.Domain.Enums;
using BloodDispatch.Optimization;
using BloodDispatch.Tests.TestSupport;

namespace BloodDispatch.Tests.Dispatch;

// =====================================================================
// Muc 6.9 - q_i (kha nang dat kham) trong rang buoc C6.
//   - Mac dinh tat: ket qua giong het truoc khi co q_i.
//   - Bat len: bo giai phai goi du nguoi de sum(p*q) >= alpha*n.
// =====================================================================

public class ScreeningPassTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 9, 0, 0, TimeSpan.FromHours(7));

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

    /// <summary>Nhom nguoi hien co dinh (khong ngau nhien) de chay lai ra cung ket qua.</summary>
    private static List<DonorCandidate> Pool(int count, Func<int, double>? q = null) =>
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
            ScreeningPassProbability = q?.Invoke(i) ?? 1.0
        }).ToList();

    private static DispatchResult Solve(IReadOnlyList<DonorCandidate> pool, int units = 2)
    {
        var request = Request(units);
        return new DispatchSolver(deterministic: true)
            .Solve(request, pool, SolverOptions.ForPriority(request.Priority), Now);
    }

    [Fact]
    public void Mac_dinh_q_bang_1_va_ky_vong_bang_tong_xac_suat_phan_hoi()
    {
        var result = Solve(Pool(30));

        Assert.True(result.IsFeasible);
        Assert.All(result.Selected, s => Assert.Equal(s.Probability, s.ExpectedYield));
        Assert.Equal(result.Selected.Sum(s => s.Probability), result.ExpectedUnits);
        Assert.All(result.Selected, s => Assert.DoesNotContain("kha nang dat kham", s.Explain()));
    }

    [Fact]
    public void Dat_q_bang_1_tuong_minh_cho_ket_qua_giong_het_mac_dinh()
    {
        var a = Solve(Pool(30));
        var b = Solve(Pool(30, _ => 1.0));

        Assert.Equal(a.Selected.Select(s => s.Donor.DonorId), b.Selected.Select(s => s.Donor.DonorId));
        Assert.Equal(a.ExpectedUnits, b.ExpectedUnits);
        Assert.Equal(a.TotalCost, b.TotalCost);
    }

    [Fact]
    public void Bat_q_thi_goi_them_nguoi_de_bu_phan_khong_dat_kham()
    {
        var baseline = Solve(Pool(40));
        var withQ = Solve(Pool(40, _ => 0.6));

        Assert.True(baseline.IsFeasible);
        Assert.True(withQ.IsFeasible);
        Assert.True(withQ.Selected.Count > baseline.Selected.Count,
            $"Bat q=0,6 phai goi nhieu nguoi hon: {withQ.Selected.Count} so voi {baseline.Selected.Count}");

        // Rang buoc C6 tren p*q van duoc thoa
        Assert.True(withQ.ExpectedUnits >= withQ.RequiredExpectedUnits - 1e-6);
        Assert.Equal(withQ.Selected.Sum(s => s.Probability * 0.6), withQ.ExpectedUnits, 9);
        Assert.All(withQ.Selected, s => Assert.Contains("kha nang dat kham", s.Explain()));
    }

    [Fact]
    public void Q_qua_thap_thi_bao_khong_kha_thi_thay_vi_goi_thieu()
    {
        // Mot nguoi, q rat thap: khong the dat alpha*n
        var result = Solve(Pool(1, _ => 0.05), units: 1);
        Assert.False(result.IsFeasible);

        // Phai dung o buoc kiem tra truoc (tong p*q < alpha*n), voi ky vong
        // tinh tren p*q - DispatchService dua vao trang thai nay de noi rong
        // ban kinh / nhom mau.
        Assert.Equal("INSUFFICIENT_POOL", result.SolverStatus);
        var only = Assert.Single(result.NotSelected);
        Assert.Equal(only.Probability * 0.05, result.ExpectedUnits, 9);
    }

    [Theory]
    [InlineData(0.0, 0.9)]
    [InlineData(0.8, 0.0)]
    [InlineData(1.01, 0.9)]
    [InlineData(0.8, -0.1)]
    [InlineData(double.NaN, 0.9)]
    [InlineData(0.8, double.NaN)]
    public void Ti_le_khong_hop_le_bi_chan_luc_khoi_dong(double first, double repeat)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScreeningPassModel(first, repeat));
    }

    [Fact]
    public void Nguoi_chua_tung_hien_dung_ti_le_rieng()
    {
        var m = new ScreeningPassModel(0.7, 0.95);
        Assert.Equal(0.7, m.For(int.MaxValue));
        Assert.Equal(0.95, m.For(0));
        Assert.Equal(0.95, m.For(30));
    }

    [Fact]
    public void Cau_hinh_mac_dinh_khong_bat_q()
    {
        Assert.Null(SolverTuning.Default.ScreeningPass);
        Assert.Equal(1.0, SolverTuning.Default.ScreeningPassFor(int.MaxValue));
        Assert.Equal(1.0, SolverTuning.MachineLearning.ScreeningPassFor(12));
    }

    // ---------------------------------------------------------------
    // Qua DispatchService (duong thuc te tu API)
    // ---------------------------------------------------------------

    [Fact]
    public async Task Dieu_phoi_mac_dinh_khong_hien_kha_nang_dat_kham()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        TestDb.AddDonors(db, 10);
        var r = TestDb.AddRequest(db, h);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.True(res.IsFeasible);
        Assert.All(res.Selected, s => Assert.DoesNotContain("kha nang dat kham", s.Reason));
    }

    [Fact]
    public async Task Dieu_phoi_khi_bat_q_truyen_ti_le_xuong_bo_giai()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        TestDb.AddDonors(db, 10);   // TestDb: chua ai tung hien -> dung FirstTimeRate
        var r = TestDb.AddRequest(db, h);
        await db.SaveChangesAsync();

        var tuning = SolverTuning.Default with { ScreeningPass = new ScreeningPassModel(0.5, 0.9) };
        var res = await Services.Dispatch(db, new RecordingNotifier(), tuning).DispatchAsync(r.Id);

        Assert.True(res.IsFeasible);
        Assert.NotEmpty(res.Selected);
        Assert.All(res.Selected, s => Assert.Contains("kha nang dat kham", s.Reason));
        // Ky vong tinh tren p*q: dung bang tong p * 0,5
        Assert.Equal(Math.Round(res.Selected.Sum(s => s.PredictedProbability) * 0.5, 2),
                     res.ExpectedUnits, 1);
    }
}
