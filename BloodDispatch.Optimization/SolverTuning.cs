namespace BloodDispatch.Optimization;

// =====================================================================
// Hieu chinh tham so bo giai theo cach uoc luong xac suat.
//
// Vi sao can: he so an toan alpha cua tung muc uu tien (2,2 / 1,8 / 1,5)
// duoc chon khi xac suat con tinh bang cong thuc tay - cong thuc nay uoc
// luong CAO GAP KHOANG 2,2 LAN thuc te. Mo hinh hoc may cho xac suat
// trung thuc, neu giu nguyen alpha thi rang buoc C6 thuc chat chat gap
// doi: goi nhieu nguoi hon, nguoi hien bo cuoc nhieu hon.
//
// Gia tri chot tu mo phong 12 thang, 10 hat ngau nhien:
//   - Cong thuc tay : AlphaScale = 1,0 ; RarityWeight = 2 (mac dinh)
//   - Hoc may       : AlphaScale = 0,5 ; RarityWeight = 3
//     -> dap ung +1,95 diem so voi cong thuc tay (p = 0,0004, 10/10 hat),
//        ty le bo cuoc tuong duong.
// =====================================================================

public sealed record SolverTuning(double AlphaScale = 1.0, double? RarityWeight = null)
{
    /// <summary>Khong hieu chinh gi - dung cho cong thuc tay.</summary>
    public static SolverTuning Default { get; } = new();

    /// <summary>Cau hinh chot cho mo hinh hoc may.</summary>
    public static SolverTuning MachineLearning { get; } = new(0.5, 3.0);

    /// <summary>Trong so do quy hiem thuc te dang dung (null = mac dinh cua SolverOptions).</summary>
    public double EffectiveRarityWeight => RarityWeight ?? new SolverOptions().L2Rarity;

    /// <summary>Ap hieu chinh len bo tham so cua mot muc uu tien.</summary>
    public SolverOptions Apply(SolverOptions o)
    {
        if (AlphaScale != 1.0) o = o.WithAlpha(o.Alpha * AlphaScale);
        if (RarityWeight is { } l2) o = o.WithRarity(l2);
        return o;
    }
}