using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Optimization;

// =====================================================================
// Bang tuong thich nhom mau hong cau (rang buoc cung C1).
//
// Nguyen tac:
//   - Rh: benh nhan Rh duong nhan duoc ca Rh duong va Rh am.
//         Benh nhan Rh am CHI nhan duoc Rh am.
//   - ABO: benh nhan O chi nhan O; A nhan A va O; B nhan B va O;
//          AB nhan moi nhom (nguoi nhan pho quat).
//
// Luu y: bang nay dung cho HONG CAU. Voi huyet tuong quan he dao nguoc
// (AB la nguoi cho pho quat). Pham vi de tai chi xu ly hong cau.
// =====================================================================

public static class BloodCompatibility
{
    public static bool CanReceive(
        BloodGroup patientGroup, RhFactor patientRh,
        BloodGroup donorGroup, RhFactor donorRh)
    {
        // Benh nhan Rh am khong nhan duoc mau Rh duong
        if (patientRh == RhFactor.Negative && donorRh == RhFactor.Positive)
            return false;

        return patientGroup switch
        {
            BloodGroup.AB => true,
            BloodGroup.A => donorGroup is BloodGroup.A or BloodGroup.O,
            BloodGroup.B => donorGroup is BloodGroup.B or BloodGroup.O,
            BloodGroup.O => donorGroup == BloodGroup.O,
            _ => false
        };
    }

    /// <summary>
    /// Muc phat khi dung nhom mau quy hon muc can thiet.
    ///
    /// Ly do: nhom O la nguon duy nhat dung duoc cho ca cap cuu chua kip
    /// xac dinh nhom mau, va Rh am chi chiem khoang 0,1% dan so. Neu he
    /// thong cu thieu A la lay O thi se can kiet nguon O.
    /// Day la thanh phan "thiet hai nguon hien" trong ham chi phi.
    /// </summary>
    public static double RarityPenalty(
        BloodGroup patientGroup, RhFactor patientRh,
        BloodGroup donorGroup, RhFactor donorRh)
    {
        double penalty = 0;

        // Dung nhom pho quat hon ve ABO (vi du O cho benh nhan A)
        if (donorGroup != patientGroup)
            penalty += 1.0;

        // Dung Rh am cho benh nhan Rh duong - rat lang phi nguon quy
        if (donorRh == RhFactor.Negative && patientRh == RhFactor.Positive)
            penalty += 3.0;

        return penalty;
    }

    /// <summary>Danh sach cac nhom mau co the hien cho benh nhan nay.</summary>
    public static IReadOnlyList<(BloodGroup Group, RhFactor Rh)> CompatibleDonorTypes(
        BloodGroup patientGroup, RhFactor patientRh)
    {
        var all = new[]
        {
            (BloodGroup.A,  RhFactor.Positive), (BloodGroup.A,  RhFactor.Negative),
            (BloodGroup.B,  RhFactor.Positive), (BloodGroup.B,  RhFactor.Negative),
            (BloodGroup.AB, RhFactor.Positive), (BloodGroup.AB, RhFactor.Negative),
            (BloodGroup.O,  RhFactor.Positive), (BloodGroup.O,  RhFactor.Negative),
        };

        return all
            .Where(t => CanReceive(patientGroup, patientRh, t.Item1, t.Item2))
            .ToList();
    }

    public static string Display(BloodGroup g, RhFactor rh)
        => $"{g}{(rh == RhFactor.Positive ? "+" : "-")}";
}