using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cua man "Trang chu" dieu phoi vien.
// =====================================================================

public sealed class DispatcherHomeDto
{
    public Guid? HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;

    public DispatcherStatsDto Stats { get; set; } = new();

    /// <summary>Yeu cau can xu ly ngay, sap theo han chot.</summary>
    public List<ActionItemDto> ActionItems { get; set; } = new();

    /// <summary>Ton kho 8 nhom. Rong khi Admin xem tat ca benh vien.</summary>
    public List<InventoryItemDto> Inventory { get; set; } = new();

    /// <summary>Ton kho duoi muc nay to do.</summary>
    public int LowStockUnits { get; set; }
}

public sealed class DispatcherStatsDto
{
    public int OpenRequests { get; set; }

    /// <summary>Nguoi da nhan loi, dang tren duong den.</summary>
    public int DonorsOnTheWay { get; set; }

    /// <summary>So lan hien da xac nhan hom nay (tu 0 gio).</summary>
    public int UnitsCollectedToday { get; set; }

    public int CallsSentToday { get; set; }
}

public sealed class ActionItemDto
{
    public Guid RequestId { get; set; }
    public string BloodGroupText { get; set; } = string.Empty;

    /// <summary>Che pham can (muc 6.4).</summary>
    public BloodComponent Component { get; set; } = BloodComponent.WholeBlood;
    public string ComponentText { get; set; } = string.Empty;

    public string Priority { get; set; } = string.Empty;
    public int UnitsRemaining { get; set; }
    public DateTimeOffset Deadline { get; set; }
    public int MinutesRemaining { get; set; }

    /// <summary>Con duoi 60 phut toi han chot.</summary>
    public bool DeadlineSoon { get; set; }

    /// <summary>Chua chay thuat toan dot nao.</summary>
    public bool NotDispatched { get; set; }

    /// <summary>So nguoi da nhan loi, cho xac nhan tai benh vien.</summary>
    public int AwaitingConfirmation { get; set; }

    /// <summary>
    /// So nguoi tu huy trong 60 phut qua ma yeu cau van con thieu nguoi:
    /// dieu phoi vien can goi dot tiep theo de bu vao.
    /// </summary>
    public int RecentCancellations { get; set; }
}

/// <summary>Ket qua tim loi goi "dang den" theo ma QR cua nguoi hien.</summary>
public sealed class ArrivalLookupDto
{
    public Guid RequestId { get; set; }
    public Guid CallId { get; set; }
    public string DonorName { get; set; } = string.Empty;
    public string DonorBloodGroupText { get; set; } = string.Empty;
    public string RequestBloodGroupText { get; set; } = string.Empty;
    public int UnitsRemaining { get; set; }

    // ---- Muc 6.9: de nhan vien chuan bi kham nhanh ----

    /// <summary>Gio den du kien (nguoi hien bao, hoac uoc tinh).</summary>
    public DateTimeOffset? ExpectedArrivalAt { get; set; }

    /// <summary>true = gio do nguoi hien tu bao; false = he thong uoc tinh.</summary>
    public bool EtaReportedByDonor { get; set; }

    /// <summary>So lan da hien ghi nhan trong he thong.</summary>
    public int DonationCount { get; set; }

    public DateOnly? LastDonationDate { get; set; }

    /// <summary>Phieu khai truoc. Null = nguoi hien chua khai.</summary>
    public PreScreeningStaffViewDto? PreScreening { get; set; }
}