using BloodDispatch.Domain.Enums;
using BloodDispatch.Optimization;

namespace BloodDispatch.Tests.Inventory;

// =====================================================================
// Muc 6.4 - quy tac theo che pham: tuong thich nhom mau va gian cach.
// Bang dung duoc viet tay tung o, khong suy ra tu chinh code dang kiem.
// =====================================================================

public class BloodComponentRulesTests
{
    private static readonly BloodGroup[] Groups = { BloodGroup.A, BloodGroup.B, BloodGroup.AB, BloodGroup.O };
    private static readonly RhFactor[] Rhs = { RhFactor.Positive, RhFactor.Negative };

    /// <summary>Huyet tuong: (nguoi nhan, nguoi cho) hop le - viet tay.</summary>
    private static readonly HashSet<(BloodGroup Patient, BloodGroup Donor)> PlasmaOk = new()
    {
        (BloodGroup.O, BloodGroup.O), (BloodGroup.O, BloodGroup.A), (BloodGroup.O, BloodGroup.B), (BloodGroup.O, BloodGroup.AB),
        (BloodGroup.A, BloodGroup.A), (BloodGroup.A, BloodGroup.AB),
        (BloodGroup.B, BloodGroup.B), (BloodGroup.B, BloodGroup.AB),
        (BloodGroup.AB, BloodGroup.AB)
    };

    [Fact]
    public void Huyet_tuong_theo_quy_tac_nguoc_va_khong_xet_Rh()
    {
        foreach (var p in Groups)
        foreach (var d in Groups)
        foreach (var pr in Rhs)
        foreach (var dr in Rhs)
            Assert.Equal(PlasmaOk.Contains((p, d)),
                BloodComponents.CanReceive(BloodComponent.Plasma, p, pr, d, dr));
    }

    [Fact]
    public void Tieu_cau_ABO_theo_huyet_tuong_Rh_theo_hong_cau()
    {
        foreach (var p in Groups)
        foreach (var d in Groups)
        foreach (var pr in Rhs)
        foreach (var dr in Rhs)
        {
            bool expected = PlasmaOk.Contains((p, d))
                            && !(pr == RhFactor.Negative && dr == RhFactor.Positive);
            Assert.Equal(expected, BloodComponents.CanReceive(BloodComponent.Platelets, p, pr, d, dr));
        }
    }

    [Theory]
    [InlineData(BloodComponent.WholeBlood)]
    [InlineData(BloodComponent.RedCells)]
    public void Mau_toan_phan_va_hong_cau_giu_nguyen_quy_tac_cu(BloodComponent c)
    {
        foreach (var p in Groups)
        foreach (var d in Groups)
        foreach (var pr in Rhs)
        foreach (var dr in Rhs)
            Assert.Equal(BloodCompatibility.CanReceive(p, pr, d, dr),
                BloodComponents.CanReceive(c, p, pr, d, dr));
    }

    [Fact]
    public void Vi_du_quen_thuoc_dung_nhu_sach()
    {
        // Hong cau: O- cho moi nguoi; AB+ nhan moi nhom
        Assert.True(BloodComponents.CanReceive(BloodComponent.RedCells, BloodGroup.AB, RhFactor.Positive, BloodGroup.O, RhFactor.Negative));
        Assert.False(BloodComponents.CanReceive(BloodComponent.RedCells, BloodGroup.O, RhFactor.Positive, BloodGroup.AB, RhFactor.Positive));
        // Huyet tuong: AB cho moi nguoi; O chi cho O
        Assert.True(BloodComponents.CanReceive(BloodComponent.Plasma, BloodGroup.O, RhFactor.Negative, BloodGroup.AB, RhFactor.Positive));
        Assert.False(BloodComponents.CanReceive(BloodComponent.Plasma, BloodGroup.A, RhFactor.Positive, BloodGroup.O, RhFactor.Positive));
    }

    [Theory]
    [InlineData(null, 84)]
    [InlineData(BloodComponent.WholeBlood, 84)]
    [InlineData(BloodComponent.RedCells, 84)]
    [InlineData(BloodComponent.Platelets, 14)]
    [InlineData(BloodComponent.Plasma, 14)]
    public void Gian_cach_theo_loai_da_hien_lan_gan_nhat(BloodComponent? last, int days)
    {
        Assert.Equal(days, BloodComponents.MinGapDays(last, new SolverOptions()));
    }

    [Fact]
    public void Ban_sao_tuy_chon_giu_gian_cach_gan_tach()
    {
        var o = new SolverOptions { MinApheresisGapDays = 21 };
        Assert.Equal(21, o.WithAlpha(2.0).MinApheresisGapDays);
        Assert.Equal(21, o.WithCallLimit(false).MinApheresisGapDays);
        Assert.Equal(21, o.WithRarity(5).MinApheresisGapDays);
        Assert.Equal(21, o.WithPinned(new HashSet<Guid>()).MinApheresisGapDays);
    }

    [Fact]
    public void Chi_tieu_cau_va_huyet_tuong_la_gan_tach()
    {
        Assert.True(BloodComponents.IsApheresis(BloodComponent.Platelets));
        Assert.True(BloodComponents.IsApheresis(BloodComponent.Plasma));
        Assert.False(BloodComponents.IsApheresis(BloodComponent.WholeBlood));
        Assert.False(BloodComponents.IsApheresis(BloodComponent.RedCells));
    }

    // ---------------------------------------------------------------
    // Qua bo giai
    // ---------------------------------------------------------------

    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7));

    private static DonorCandidate Donor(int i, BloodGroup g, RhFactor rh = RhFactor.Positive,
        int weeks = int.MaxValue, BloodComponent? last = null) => new()
    {
        DonorId = new Guid(i, 0, 0, new byte[8]),
        DisplayName = "D" + i,
        BloodGroup = g,
        RhFactor = rh,
        DistanceMeters = 1000 + i * 100,
        TravelTimeMinutes = 5,
        WeeksSinceLastDonation = weeks,
        RecentCallCount = 0,
        IsAvailable = true,
        HealthEligible = true,
        Age = 30,
        WeightKg = 60,
        LastDonationComponent = last
    };

    private static DispatchResult Solve(BloodComponent component, BloodGroup patient, params DonorCandidate[] pool)
    {
        var req = new BloodRequestInput
        {
            RequestId = Guid.NewGuid(),
            HospitalName = "H",
            BloodGroup = patient,
            RhFactor = RhFactor.Positive,
            UnitsNeeded = 1,
            Deadline = Now.AddHours(3),
            Priority = RequestPriority.Urgent,
            Component = component
        };
        return new DispatchSolver(deterministic: true)
            .Solve(req, pool, SolverOptions.ForPriority(req.Priority), Now);
    }

    [Fact]
    public void Bo_giai_dung_quy_tac_huyet_tuong_khi_can_huyet_tuong()
    {
        // Benh nhan A can huyet tuong: AB va A dung duoc, O va B khong.
        var pool = new[]
        {
            Donor(1, BloodGroup.O), Donor(2, BloodGroup.AB), Donor(3, BloodGroup.A), Donor(4, BloodGroup.B)
        };

        var plasma = Solve(BloodComponent.Plasma, BloodGroup.A, pool);
        Assert.Equal(2, plasma.EligibleCount);
        Assert.Equal(2, plasma.ExclusionBreakdown[ExclusionReason.BloodIncompatible]);
        var eligiblePlasma = plasma.Selected.Concat(plasma.NotSelected).Select(s => s.Donor.BloodGroup).ToHashSet();
        Assert.Equal(new HashSet<BloodGroup> { BloodGroup.AB, BloodGroup.A }, eligiblePlasma);

        // Cung nhom do, can mau toan phan: O va A dung duoc (quy tac cu).
        var whole = Solve(BloodComponent.WholeBlood, BloodGroup.A, pool);
        Assert.Equal(2, whole.EligibleCount);
        var eligibleWhole = whole.Selected.Concat(whole.NotSelected).Select(s => s.Donor.BloodGroup).ToHashSet();
        Assert.Equal(new HashSet<BloodGroup> { BloodGroup.O, BloodGroup.A }, eligibleWhole);
    }

    [Fact]
    public void Gan_tach_lan_truoc_chi_can_cho_2_tuan()
    {
        // 3 tuan truoc: gan tach -> du gian cach; mau toan phan / khong ro -> chua du.
        var pool = new[]
        {
            Donor(1, BloodGroup.O, weeks: 3, last: BloodComponent.Platelets),
            Donor(2, BloodGroup.O, weeks: 3, last: BloodComponent.WholeBlood),
            Donor(3, BloodGroup.O, weeks: 3, last: null),
            Donor(4, BloodGroup.O, weeks: 1, last: BloodComponent.Plasma)
        };

        var r = Solve(BloodComponent.Platelets, BloodGroup.O, pool);

        Assert.Equal(1, r.EligibleCount);
        Assert.Equal(3, r.ExclusionBreakdown[ExclusionReason.DonationGapNotMet]);
        Assert.Equal(new Guid(1, 0, 0, new byte[8]),
            r.Selected.Concat(r.NotSelected).Single().Donor.DonorId);
    }
}
