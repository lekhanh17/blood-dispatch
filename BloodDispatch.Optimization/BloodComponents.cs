using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Optimization;

// =====================================================================
// QUY TAC THEO CHE PHAM MAU (muc 6.4)
//
// 1. Tuong thich nhom mau tuy che pham:
//    - Mau toan phan, khoi hong cau: quy tac hong cau (BloodCompatibility
//      - nhu truoc day). Nguoi cho O cho moi nhom, nguoi nhan AB nhan moi nhom.
//    - Huyet tuong: NGUOC LAI - quyet dinh boi khang the trong huyet tuong
//      nguoi cho. Huyet tuong AB cho moi nhom; huyet tuong O chi cho nhom O.
//      Khong xet Rh (huyet tuong khong co hong cau).
//    - Tieu cau (ban rut gon): ABO theo quy tac huyet tuong (tranh khang the
//      cua nguoi cho pha hong cau nguoi nhan), Rh theo quy tac hong cau (khoi
//      tieu cau con lan it hong cau). Cung nhom van duoc uu tien nho thanh
//      phan "do quy hiem" trong ham chi phi (khac nhom bi phat).
//
// 2. Gian cach giua hai lan hien - Thong tu 26/2013/TT-BYT, Dieu 6:
//    - Khoan 1: mau toan phan / khoi hong cau: toi thieu 12 tuan.
//    - Khoan 2: huyet tuong / tieu cau bang gan tach: toi thieu 02 tuan.
//    - Khoan 4: hien xen ke thi xet theo loai da hien LAN GAN NHAT.
//    Khong ro lan truoc hien gi -> tinh nhu mau toan phan (an toan hon).
//
// Mac dinh moi yeu cau la mau toan phan va moi nguoi hien "khong ro" lan
// truoc -> bo giai cho ket qua giong het truoc khi co muc 6.4.
// =====================================================================

public static class BloodComponents
{
    /// <summary>Che pham lay tu nguoi hien bang gan tach (nguoi hien mat it hong cau).</summary>
    public static bool IsApheresis(BloodComponent c) =>
        c is BloodComponent.Platelets or BloodComponent.Plasma;

    /// <summary>
    /// Benh nhan (patientGroup, patientRh) nhan duoc che pham [component] cua
    /// nguoi cho (donorGroup, donorRh) khong.
    /// </summary>
    public static bool CanReceive(
        BloodComponent component,
        BloodGroup patientGroup, RhFactor patientRh,
        BloodGroup donorGroup, RhFactor donorRh) => component switch
    {
        BloodComponent.Plasma => PlasmaAboCompatible(patientGroup, donorGroup),

        BloodComponent.Platelets =>
            PlasmaAboCompatible(patientGroup, donorGroup)
            && !(patientRh == RhFactor.Negative && donorRh == RhFactor.Positive),

        // Mau toan phan, khoi hong cau va gia tri la: quy tac hong cau.
        _ => BloodCompatibility.CanReceive(patientGroup, patientRh, donorGroup, donorRh)
    };

    /// <summary>
    /// Huyet tuong nguoi cho khong mang khang the chong hong cau nguoi nhan:
    /// AB (khong co anti-A, anti-B) cho moi nhom; A cho A va O; B cho B va O;
    /// O (co ca anti-A, anti-B) chi cho O.
    /// </summary>
    private static bool PlasmaAboCompatible(BloodGroup patient, BloodGroup donor) => donor switch
    {
        BloodGroup.AB => true,
        BloodGroup.A => patient is BloodGroup.A or BloodGroup.O,
        BloodGroup.B => patient is BloodGroup.B or BloodGroup.O,
        BloodGroup.O => patient == BloodGroup.O,
        _ => false
    };

    /// <summary>
    /// So ngay toi thieu ke tu lan hien truoc, theo loai da hien lan gan nhat
    /// (Dieu 6 khoan 4). Null = khong ro -> nhu mau toan phan.
    /// </summary>
    public static int MinGapDays(BloodComponent? lastDonated, SolverOptions o) =>
        lastDonated is { } c && IsApheresis(c) ? o.MinApheresisGapDays : o.MinGapDays;
}
