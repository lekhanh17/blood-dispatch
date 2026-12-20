namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cua man hinh Chi tiet yeu cau.
//
// Gop hai thu vao mot loi goi: tien do thu mau, va ban ghi quyet dinh
// cua tung dot goi. Bon thanh phan chi phi duoc lay tu DecisionLogs roi
// ghep vao tung loi goi, nen ung dung khong phai tu doc JSON.
// =====================================================================

public sealed class RequestDetailDto
{
    public BloodRequestDto Request { get; set; } = new();

    public int PendingCount { get; set; }

    /// <summary>Da nhan loi, dang tren duong den - cho dieu phoi vien xac nhan.</summary>
    public int AcceptedCount { get; set; }

    /// <summary>Da den va da hien that, duoc tinh vao UnitsFulfilled.</summary>
    public int DonatedCount { get; set; }

    /// <summary>Da nhan loi nhung khong den.</summary>
    public int NoShowCount { get; set; }

    public int DeclinedCount { get; set; }
    public int ExpiredCount { get; set; }

    /// <summary>Da nhan loi roi tu huy co bao truoc.</summary>
    public int CancelledCount { get; set; }

    /// <summary>
    /// Bam Dong y nhung tu khai suc khoe khong dat. Truoc day khong dem
    /// nen tong "Da gui N loi goi" tren ung dung bi thieu.
    /// </summary>
    public int HealthDeferredCount { get; set; }

    /// <summary>Da nhan loi nhung ca da dong truoc khi ai xac nhan (RequestClosed).</summary>
    public int ClosedOnTheWayCount { get; set; }

    public List<CallRoundDto> Rounds { get; set; } = new();
}

public sealed class CallRoundDto
{
    public Guid Id { get; set; }
    public int RoundNumber { get; set; }
    public int EscalationLevel { get; set; }
    public string EscalationText { get; set; } = string.Empty;

    public int CandidateCount { get; set; }
    public int SolverDurationMs { get; set; }
    public string SolverStatus { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    public double ExpectedUnits { get; set; }
    public double RequiredExpectedUnits { get; set; }
    public double TotalCost { get; set; }

    public int AcceptedCount { get; set; }
    public List<CallDto> Calls { get; set; } = new();
}

public sealed class CallDto
{
    public Guid Id { get; set; }
    public Guid DonorId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string BloodGroupText { get; set; } = string.Empty;

    /// <summary>Pending / Accepted / Declined / Snoozed / Expired / Donated / NoShow / HealthDeferred / CancelledByDonor / RequestClosed.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Ly do nguoi hien tu huy (chu hien thi), chi co khi Status = CancelledByDonor.</summary>
    public string? CancelReasonText { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }

    // ---- Muc 6.9 (chi co gia tri khi dang "Da nhan loi") ----

    /// <summary>Gio den du kien: nguoi hien bao, hoac uoc tinh tu luc nhan loi.</summary>
    public DateTimeOffset? ExpectedArrivalAt { get; set; }

    /// <summary>true = gio do nguoi hien tu bao.</summary>
    public bool EtaReportedByDonor { get; set; }

    /// <summary>Null = chua khai phieu; "Submitted" = da khai; "Flagged" = co diem can luu y.</summary>
    public string? PreScreeningStatus { get; set; }

    /// <summary>
    /// Ho ten va so dien thoai THAT - chi co khi nguoi nay da nhan loi
    /// (Accepted / Donated / NoShow). Truoc do dieu phoi vien chi thay ma
    /// che "ND-xxxx": khong can biet danh tinh nguoi chua dong y.
    /// </summary>
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }

    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }

    public double DistanceKm { get; set; }
    public int TravelTimeMinutes { get; set; }
    public double PredictedProbability { get; set; }

    /// <summary>Tong chi phi lam phien cua nguoi nay.</summary>
    public double Cost { get; set; }

    // Bon thanh phan cua ham chi phi, lay tu ban ghi quyet dinh.
    public double FatigueTerm { get; set; }
    public double RarityTerm { get; set; }
    public double DistanceTerm { get; set; }
    public double AvailabilityTerm { get; set; }

    /// <summary>Cau giai thich do bo cham diem sinh ra luc dieu phoi.</summary>
    public string? Reason { get; set; }
}