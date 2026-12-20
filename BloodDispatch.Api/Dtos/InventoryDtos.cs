using System.ComponentModel.DataAnnotations;
using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cua man hinh Kho mau.
//
// Luon tra du 8 nhom (A+, A-, B+, B-, AB+, AB-, O+, O-), ke ca nhom
// chua co dong nao trong co so du lieu (tra 0). Ung dung khong phai tu
// biet co nhung nhom nao.
//
// Muc 6.4: kho theo CHE PHAM va LO (han dung). "Items" van giu: tong ton
// co hong cau (mau toan phan + khoi hong cau) con dung duoc theo 8 nhom -
// dung cho the kho mau o trang chu.
// =====================================================================

public sealed class InventoryDto
{
    public Guid HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;

    /// <summary>Ton co hong cau con dung duoc, 8 nhom.</summary>
    public List<InventoryItemDto> Items { get; set; } = new();

    /// <summary>Kho theo tung che pham, moi che pham du 8 nhom (muc 6.4).</summary>
    public List<InventoryComponentDto> Components { get; set; } = new();

    /// <summary>Tong so don vi da qua han con nam trong kho (chua huy).</summary>
    public int ExpiredUnits { get; set; }

    // ---- Muc 6.8: du bao so ngay cung ung ----

    /// <summary>Du it nhat 14 ngay du lieu de du bao.</summary>
    public bool EnoughHistory { get; set; }

    /// <summary>So ngay benh vien da dung he thong.</summary>
    public int HistoryDays { get; set; }

    /// <summary>So ngay dung de tinh trung binh (toi da 28).</summary>
    public int ForecastWindowDays { get; set; }
}

public sealed class InventoryItemDto
{
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }

    /// <summary>Dang hien thi san, vd. "A+", "O-".</summary>
    public string BloodGroupText { get; set; } = string.Empty;

    public int UnitsAvailable { get; set; }

    /// <summary>Lan cap nhat gan nhat. Null = chua tung co so lieu.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class InventoryComponentDto
{
    public BloodComponent Component { get; set; }
    public string ComponentText { get; set; } = string.Empty;

    /// <summary>Han dung goi y khi nhap lo moi (so ngay).</summary>
    public int ShelfLifeDays { get; set; }

    /// <summary>Con it hon hoac bang so ngay nay thi tinh la sap het han.</summary>
    public int ExpiringSoonDays { get; set; }

    /// <summary>So ngay cung ung duoi muc nay la sap thieu (muc 6.8).</summary>
    public int ShortageDays { get; set; }

    /// <summary>So ngay cung ung duoi muc nay la can theo doi (muc 6.8).</summary>
    public int WatchDays { get; set; }

    public int UnitsAvailable { get; set; }
    public int ExpiringSoonUnits { get; set; }
    public int ExpiredUnits { get; set; }

    public List<InventoryGroupDto> Groups { get; set; } = new();
}

public sealed class InventoryGroupDto
{
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }
    public string BloodGroupText { get; set; } = string.Empty;

    /// <summary>Con dung duoc (chua qua han).</summary>
    public int UnitsAvailable { get; set; }

    /// <summary>Con dung duoc nhung het han trong ExpiringSoonDays ngay toi.</summary>
    public int ExpiringSoonUnits { get; set; }

    /// <summary>Da qua han, chua huy.</summary>
    public int ExpiredUnits { get; set; }

    /// <summary>Han dung gan nhat trong cac lo con dung duoc.</summary>
    public DateOnly? NearestExpiry { get; set; }

    /// <summary>Cac lo con don vi, theo thu tu FEFO.</summary>
    public List<InventoryLotDto> Lots { get; set; } = new();

    // ---- Muc 6.8 ----

    /// <summary>Tieu thu trung binh moi ngay trong cua so du bao.</summary>
    public double AvgDailyUse { get; set; }

    /// <summary>So ngay kho du dung (toi da 60). Null = khong tieu thu / chua du du lieu.</summary>
    public double? DaysOfSupply { get; set; }

    /// <summary>"NoData", "NoUsage", "Ok", "Watch" hoac "Shortage".</summary>
    public string SupplyStatus { get; set; } = "NoData";
}

public sealed class InventoryLotDto
{
    public Guid Id { get; set; }
    public int Units { get; set; }

    /// <summary>Null = so lieu cu, chua nhap han dung.</summary>
    public DateOnly? ExpiryDate { get; set; }

    public bool Expired { get; set; }

    /// <summary>So ngay con lai (0 = het han cuoi ngay hom nay). Null khi khong ro han.</summary>
    public int? DaysLeft { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Nhap them mot lo (cung han dung voi lo co san thi cong don).</summary>
public sealed class AddLotDto
{
    /// <summary>Chi Admin can gui; dieu phoi vien luon nhap kho benh vien minh.</summary>
    public Guid? HospitalId { get; set; }

    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }
    public BloodComponent Component { get; set; }

    [Range(1, 500)]
    public int Units { get; set; }

    /// <summary>Han dung in tren nhan. Null = dung han goi y theo che pham.</summary>
    public DateOnly? ExpiryDate { get; set; }
}

/// <summary>Sua so don vi cua mot lo (kiem ke, da phat, huy).</summary>
public sealed class AdjustLotDto
{
    [Range(0, 9999)]
    public int Units { get; set; }

    /// <summary>
    /// So don vi ung dung THAY luc mo man hinh. Khac so trong CSDL (he thong
    /// vua lay mau tu lo nay) -> 409, khong ghi de.
    /// </summary>
    public int ExpectedUnits { get; set; }

    /// <summary>"Adjusted" (kiem ke), "Issued" (da phat), "Expired" (huy vi het han).</summary>
    public InventoryMovementReason Reason { get; set; } = InventoryMovementReason.Adjusted;
}

public sealed class DiscardExpiredDto
{
    /// <summary>Chi Admin can gui.</summary>
    public Guid? HospitalId { get; set; }
}
