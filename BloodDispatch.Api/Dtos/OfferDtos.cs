using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Dtos;

// =====================================================================
// Tinh nang C - nguoi hien chu dong dang ky hien tai mot benh vien.
// =====================================================================

public sealed class CreateOfferDto
{
    public Guid HospitalId { get; set; }
    public DateOnly PreferredDate { get; set; }
    public OfferSlot Slot { get; set; }
}

public sealed class OfferSlotDto
{
    public OfferSlot Slot { get; set; }
    public string Label { get; set; } = string.Empty;
    /// <summary>"07:30"</summary>
    public string Start { get; set; } = string.Empty;
    public string End { get; set; } = string.Empty;
}

/// <summary>Nguoi hien co dang ky duoc khong, va tu ngay nao.</summary>
public sealed class OfferEligibilityDto
{
    public bool CanOffer { get; set; }

    /// <summary>Ly do khong dang ky duoc (null khi CanOffer).</summary>
    public string? Reason { get; set; }

    /// <summary>Ngay som nhat trong 7 ngay toi ma ho so cho phep hien. Null = khong co.</summary>
    public DateOnly? EarliestDate { get; set; }
    public DateOnly LatestDate { get; set; }

    /// <summary>Ngay duoc hien lai theo gian cach (null = chua hien lan nao).</summary>
    public DateOnly? NextEligibleDate { get; set; }

    public List<OfferSlotDto> Slots { get; set; } = new();
}

/// <summary>Mot dang ky cua chinh nguoi hien.</summary>
public sealed class MyOfferDto
{
    public Guid Id { get; set; }
    public Guid HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;
    public DateOnly PreferredDate { get; set; }
    public OfferSlot Slot { get; set; }
    public string SlotText { get; set; } = string.Empty;

    /// <summary>Pending / Accepted / Declined / Cancelled / Completed / NoShow / Expired.</summary>
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? ScheduledAt { get; set; }
    public string? DeclineReasonText { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public bool CanCancel { get; set; }
}

/// <summary>Mot dang ky trong hop thu cua benh vien.</summary>
public sealed class InboxOfferDto
{
    public Guid Id { get; set; }
    public Guid DonorId { get; set; }
    public string DonorName { get; set; } = string.Empty;
    public string? DonorPhone { get; set; }
    public string BloodGroupText { get; set; } = string.Empty;
    public bool BloodGroupVerified { get; set; }
    public int Age { get; set; }
    public int DonationCount { get; set; }

    public DateOnly PreferredDate { get; set; }
    public OfferSlot Slot { get; set; }
    public string SlotText { get; set; } = string.Empty;
    public DateTimeOffset WindowStart { get; set; }
    public DateTimeOffset WindowEnd { get; set; }

    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? ScheduledAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Kiem lai dieu kien hien luc xem (nguoi hien co the vua hien o noi khac).</summary>
    public bool EligibleNow { get; set; }
    public string? IneligibleReason { get; set; }

    /// <summary>Completed: lan hien da tao, de ghi nhom mau xet nghiem (tinh nang B).</summary>
    public Guid? DonationId { get; set; }
    public bool BloodTestRecorded { get; set; }

    /// <summary>Accepted: yeu cau mau toan phan dang mo ma don vi nay tinh vao duoc.</summary>
    public List<OfferRequestOptionDto> CompatibleRequests { get; set; } = new();
}

public sealed class OfferRequestOptionDto
{
    public Guid RequestId { get; set; }
    public string BloodGroupText { get; set; } = string.Empty;
    public int UnitsRemaining { get; set; }
    public string Priority { get; set; } = string.Empty;
    public DateTimeOffset Deadline { get; set; }
}

public sealed class AcceptOfferDto
{
    /// <summary>Gio hen; null = dau khung gio (hoac 15 phut toi neu khung da bat dau).</summary>
    public DateTimeOffset? ScheduledAt { get; set; }
}

public sealed class DeclineOfferDto
{
    public string ReasonCode { get; set; } = string.Empty;
}

public sealed class CompleteOfferDto
{
    /// <summary>Tinh don vi nay vao yeu cau mau nao (null = khong tinh, vd. nhap kho).</summary>
    public Guid? BloodRequestId { get; set; }
}

public sealed class OfferActionResultDto
{
    public Guid Id { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset? ScheduledAt { get; set; }
    public Guid? DonationId { get; set; }
    public bool CountedTowardRequest { get; set; }
    public string? RequestStatus { get; set; }
    public string Message { get; set; } = string.Empty;
}
