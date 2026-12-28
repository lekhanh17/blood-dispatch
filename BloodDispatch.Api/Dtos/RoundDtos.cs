using BloodDispatch.Domain.Enums;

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

    // ---- Tinh nang B: nhom mau da xac minh ----

    /// <summary>Nhom mau nguoi hien da duoc benh vien xet nghiem xac minh.</summary>
    public bool BloodGroupVerified { get; set; }

    /// <summary>Lan hien tuong ung (chi khi Status = Donated) - de ghi ket qua xet nghiem.</summary>
    public Guid? DonationId { get; set; }

    /// <summary>Nhom mau theo xet nghiem cua don vi nay. Null = chua ghi.</summary>
    public string? TestedBloodGroupText { get; set; }

    /// <summary>Don vi nay khong dung duoc cho yeu cau (sai nhom), da tru khoi so da du.</summary>
    public bool ExcludedFromRequest { get; set; }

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

    // ---- Lien he truc tiep (goi / SMS / Zalo) ----

    /// <summary>
    /// None / Visible / Available / Waiting / NoConsent / NoPhone - xem
    /// ContactState. Available: so dien thoai KHONG co o day, chi tra ve khi
    /// bam lien he (POST .../contact) de moi lan lo so deu duoc ghi lai.
    /// </summary>
    public string ContactState { get; set; } = nameof(Services.ContactState.None);

    /// <summary>Waiting: tu luc nay moi duoc lien he truc tiep.</summary>
    public DateTimeOffset? ContactAvailableAt { get; set; }

    /// <summary>Lan lien he truc tiep gan nhat (de dieu phoi vien khac khong goi chong len).</summary>
    public DateTimeOffset? LastContactAt { get; set; }
    public string? LastContactChannel { get; set; }
    public string? LastContactByName { get; set; }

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

/// <summary>Dieu phoi vien bam Goi / SMS / Zalo voi mot nguoi da duoc chon.</summary>
public sealed class LogContactDto
{
    public ContactChannel Channel { get; set; }
}

/// <summary>So de app mo ung dung goi / nhan tin; lan lien he nay da duoc ghi lai.</summary>
public sealed class DirectContactResultDto
{
    public string Phone { get; set; } = string.Empty;
    public string? Name { get; set; }
    public ContactChannel Channel { get; set; }
    public DateTimeOffset ContactedAt { get; set; }
}
/// <summary>Ket qua xet nghiem nhom mau cua mot don vi (tinh nang B).</summary>
public sealed class BloodTestDto
{
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }
}

public sealed class BloodTestResultDto
{
    public Guid DonationId { get; set; }
    public string DeclaredBloodGroupText { get; set; } = string.Empty;
    public string TestedBloodGroupText { get; set; } = string.Empty;

    /// <summary>Xet nghiem trung voi nhom mau nguoi hien da khai.</summary>
    public bool Matched { get; set; }

    /// <summary>Don vi khong dung duoc cho yeu cau, da tru khoi so da du.</summary>
    public bool ExcludedFromRequest { get; set; }

    /// <summary>Yeu cau da dong vi du mau nay duoc mo lai de goi them nguoi.</summary>
    public bool RequestReopened { get; set; }

    public string? RequestStatus { get; set; }
    public int? UnitsFulfilled { get; set; }
    public int? UnitsNeeded { get; set; }
    public string Message { get; set; } = string.Empty;
}
