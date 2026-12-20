using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Services;

// =====================================================================
// THONG TIN HIEN THI VA BAO QUAN THEO CHE PHAM (muc 6.4)
//
// Han dung MAC DINH khi nhap lo moi ma khong go han. Dieu phoi vien nen
// nhap dung han in tren nhan tui mau; so duoi day chi la goi y:
//   - Mau toan phan:  35 ngay (chat chong dong CPDA-1, 2-6 do C) -
//                     Thong tu 26/2013/TT-BYT (CPD chi 21 ngay).
//   - Khoi hong cau:  42 ngay (co dung dich bao quan, 2-6 do C).
//   - Khoi tieu cau:  5 ngay (20-24 do C, lac lien tuc).
//   - Huyet tuong tuoi dong lanh: 12 thang (-18 den -25 do C) - TT26 Dieu
//                     33; duoi -25 do C duoc 24 thang, chon muc ngan hon cho
//                     an toan.
//
// "Sap het han": nguong de canh bao som, do du an chon (khong phai quy
// dinh): tieu cau 1 ngay, huyet tuong 30 ngay, con lai 7 ngay.
//
// Nguong so ngay cung ung (muc 6.8), cung do du an chon, theo thoi gian
// bao quan cua tung che pham (tieu cau song 5 ngay thi khong the doi du 7):
//   - mau toan phan / hong cau: duoi 7 ngay sap thieu, duoi 14 can theo doi;
//   - tieu cau: duoi 2 ngay sap thieu, duoi 3 can theo doi;
//   - huyet tuong: duoi 14 ngay sap thieu, duoi 30 can theo doi.
// =====================================================================

public static class ComponentInfo
{
    /// <summary>Thu tu hien thi co dinh.</summary>
    public static readonly BloodComponent[] All =
    {
        BloodComponent.WholeBlood, BloodComponent.RedCells,
        BloodComponent.Platelets, BloodComponent.Plasma
    };

    public static string Text(BloodComponent c) => c switch
    {
        BloodComponent.WholeBlood => "Máu toàn phần",
        BloodComponent.RedCells => "Khối hồng cầu",
        BloodComponent.Platelets => "Khối tiểu cầu",
        BloodComponent.Plasma => "Huyết tương tươi đông lạnh",
        _ => c.ToString()
    };

    public static int ShelfLifeDays(BloodComponent c) => c switch
    {
        BloodComponent.WholeBlood => 35,
        BloodComponent.RedCells => 42,
        BloodComponent.Platelets => 5,
        BloodComponent.Plasma => 365,
        _ => 35
    };

    public static int ExpiringSoonDays(BloodComponent c) => c switch
    {
        BloodComponent.Platelets => 1,
        BloodComponent.Plasma => 30,
        _ => 7
    };

    /// <summary>So ngay cung ung duoi muc nay: "sap thieu" (muc 6.8).</summary>
    public static int ShortageDays(BloodComponent c) => c switch
    {
        BloodComponent.Platelets => 2,
        BloodComponent.Plasma => 14,
        _ => 7
    };

    /// <summary>So ngay cung ung duoi muc nay: "can theo doi" (muc 6.8).</summary>
    public static int WatchDays(BloodComponent c) => c switch
    {
        BloodComponent.Platelets => 3,
        BloodComponent.Plasma => 30,
        _ => 14
    };

    /// <summary>Han dung goi y cho lo nhap hom nay.</summary>
    public static DateOnly DefaultExpiry(BloodComponent c, DateOnly today) => today.AddDays(ShelfLifeDays(c));

    /// <summary>Che pham co hong cau - dung cho the "kho mau" o trang chu.</summary>
    public static bool HasRedCells(BloodComponent c) =>
        c is BloodComponent.WholeBlood or BloodComponent.RedCells;
}
