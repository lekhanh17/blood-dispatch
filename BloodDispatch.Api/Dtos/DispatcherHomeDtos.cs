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

    /// <summary>
    /// Muc 6.8: nhom / che pham sap thieu hoac can theo doi, it ngay nhat
    /// truoc. Rong khi Admin xem tat ca benh vien hoac chua du du lieu.
    /// </summary>
    public List<SupplyAlertDto> SupplyAlerts { get; set; } = new();

    /// <summary>Benh vien du du lieu de du bao chua (muc 6.8).</summary>
    public bool SupplyForecastReady { get; set; }

    /// <summary>Tinh nang C: dang ky hien dang cho benh vien xac nhan.</summary>
    public int PendingOffers { get; set; }

    /// <summary>Tinh nang C: lich hien da hen, chua toi / dang trong khung gio.</summary>
    public int UpcomingOffers { get; set; }
}

/// <summary>Mot canh bao sap thieu mau (muc 6.8).</summary>
public sealed class SupplyAlertDto
{
    public string BloodGroupText { get; set; } = string.Empty;
    public BloodComponent Component { get; set; }
    public string ComponentText { get; set; } = string.Empty;
    public int UnitsAvailable { get; set; }
    public double AvgDailyUse { get; set; }
    public double DaysOfSupply { get; set; }

    /// <summary>"Shortage" hoac "Watch".</summary>
    public string Status { get; set; } = string.Empty;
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

    /// <summary>
    /// Nhom mau da duoc benh vien xet nghiem xac minh (tinh nang B). false =
    /// tu khai: nhan vien nen kiem tra nhom mau nhanh truoc khi lay mau.
    /// </summary>
    public bool DonorBloodGroupVerified { get; set; }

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
// =====================================================================
// Tinh nang D - quet QR ky so tai benh vien.
// =====================================================================

public sealed class ScanDto
{
    /// <summary>Noi dung ma QR doc duoc (dang "BD1....").</summary>
    public string Qr { get; set; } = string.Empty;
}

public sealed class ScanResultDto
{
    /// <summary>"Arrival" (dang toi theo loi goi) / "Offer" (co lich hen) / "WalkIn" (tu den).</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Kind = Arrival: nhu man tiep nhan cu.</summary>
    public ArrivalLookupDto? Arrival { get; set; }

    /// <summary>Kind = Offer: lich hen de xac nhan Da hien.</summary>
    public Guid? OfferId { get; set; }
    public DateTimeOffset? OfferScheduledAt { get; set; }

    /// <summary>Ho so toi thieu de nhan vien kham sang loc.</summary>
    public WalkInDonorDto Donor { get; set; } = new();

    /// <summary>Ma QR con dung toi luc nay (ghi nhan nguoi tu den truoc gio nay).</summary>
    public DateTimeOffset QrExpiresAt { get; set; }
}

public sealed class WalkInDonorDto
{
    public Guid DonorId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Age { get; set; }
    public decimal WeightKg { get; set; }
    public string Gender { get; set; } = string.Empty;
    public string BloodGroupText { get; set; } = string.Empty;
    public bool BloodGroupVerified { get; set; }
    public DateOnly? LastDonationDate { get; set; }
    public DateOnly? NextEligibleDate { get; set; }
    public int DonationCount { get; set; }
    public bool EligibleNow { get; set; }
    public string? IneligibleReason { get; set; }

    /// <summary>Yeu cau mau toan phan dang mo ma lan hien nay tinh vao duoc.</summary>
    public List<OfferRequestOptionDto> CompatibleRequests { get; set; } = new();
}

public sealed class WalkInDto
{
    /// <summary>Gui lai chinh ma QR vua quet (con han): chung minh nguoi hien dang co mat.</summary>
    public string Qr { get; set; } = string.Empty;
    public Guid? BloodRequestId { get; set; }
}

public sealed class WalkInResultDto
{
    public Guid DonationId { get; set; }
    public bool CountedTowardRequest { get; set; }
    public string? RequestStatus { get; set; }
    public string Message { get; set; } = string.Empty;
}

/// <summary>Ma QR cua the nguoi hien (tinh nang D).</summary>
public sealed class DonorQrDto
{
    public string Payload { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>
    /// So giay con hieu luc tinh tu luc tra loi. Ung dung dem theo so nay chu
    /// khong so ExpiresAt voi dong ho dien thoai (may ao hay may cai gio tay
    /// co the lech ca chuc phut).
    /// </summary>
    public int ExpiresInSeconds { get; set; }
}
