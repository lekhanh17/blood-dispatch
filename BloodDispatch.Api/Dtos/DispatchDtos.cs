using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO - doi tuong truyen du lieu giua API va ung dung di dong.
//
// KHONG BAO GIO tra thang entity cua EF Core ra ngoai API. Ba ly do:
//   1. Entity co thuoc tinh dieu huong (Donor.Calls, Call.CallRound...)
//      gay vong lap vo han khi tuan tu hoa JSON.
//   2. Entity chua truong nhay cam (UserId, toa do chinh xac) khong nen
//      lo ra cho ung dung nguoi hien.
//   3. Doi cau truc bang se lam vo hop dong API neu tra thang entity.
// =====================================================================

/// <summary>Dieu phoi vien tao mot yeu cau mau khan cap.</summary>
public sealed class CreateRequestDto
{
    public Guid HospitalId { get; set; }
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }

    /// <summary>Che pham can (muc 6.4). Khong gui = mau toan phan.</summary>
    public BloodComponent Component { get; set; } = BloodComponent.WholeBlood;

    public int UnitsNeeded { get; set; }
    public DateTimeOffset Deadline { get; set; }
    public RequestPriority Priority { get; set; }
}

/// <summary>Thong tin mot yeu cau mau kem tien do.</summary>
public sealed class BloodRequestDto
{
    public Guid Id { get; set; }
    public string HospitalName { get; set; } = string.Empty;
    public string BloodGroupText { get; set; } = string.Empty;

    /// <summary>Che pham can (muc 6.4).</summary>
    public BloodComponent Component { get; set; } = BloodComponent.WholeBlood;
    public string ComponentText { get; set; } = string.Empty;

    public int UnitsNeeded { get; set; }
    public int UnitsFulfilled { get; set; }
    public DateTimeOffset Deadline { get; set; }
    public string Priority { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int EscalationLevel { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public int TotalCallsSent { get; set; }
    public int TotalAccepted { get; set; }
    public int MinutesRemaining { get; set; }
}

/// <summary>Mot nguoi duoc thuat toan de xuat goi.</summary>
public sealed class SelectedDonorDto
{
    public Guid DonorId { get; set; }
    public Guid CallId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string BloodGroupText { get; set; } = string.Empty;

    /// <summary>Nhom mau da duoc benh vien xet nghiem xac minh (tinh nang B).</summary>
    public bool BloodGroupVerified { get; set; }

    public double DistanceKm { get; set; }
    public int TravelTimeMinutes { get; set; }
    public double PredictedProbability { get; set; }
    public double Cost { get; set; }

    /// <summary>Vi do va kinh do de ve len ban do.</summary>
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    /// <summary>Cau giai thich hien tren man hinh De xuat goi.</summary>
    public string Reason { get; set; } = string.Empty;
}

/// <summary>So ung vien bi loai theo tung ly do.</summary>
public sealed class ExclusionDto
{
    public string Reason { get; set; } = string.Empty;
    public string ReasonText { get; set; } = string.Empty;
    public int Count { get; set; }
}

/// <summary>Ton kho mau cua mot benh vien khac - goi y khi khong kha thi.</summary>
public sealed class InventoryHintDto
{
    public string HospitalName { get; set; } = string.Empty;
    public int UnitsAvailable { get; set; }
    public double DistanceKm { get; set; }
}

/// <summary>Ket qua mot lan dieu phoi.</summary>
public sealed class DispatchResponseDto
{
    /// <summary>Dung khi kho con du mau, khong can goi ai.</summary>
    public bool ServedFromInventory { get; set; }

    public bool IsFeasible { get; set; }
    public int EscalationLevel { get; set; }
    public string EscalationText { get; set; } = string.Empty;

    public Guid? CallRoundId { get; set; }
    public int RoundNumber { get; set; }

    /// <summary>Toa do benh vien va ban kinh tim kiem cua bac leo thang da dung.
    /// Dung de dinh tam ban do va ve vong ban kinh.</summary>
    public double HospitalLatitude { get; set; }
    public double HospitalLongitude { get; set; }
    public double SearchRadiusMeters { get; set; }

    public string SolverStatus { get; set; } = string.Empty;
    public int SolverDurationMs { get; set; }

    public int CandidatePoolSize { get; set; }
    public int EligibleCount { get; set; }
    public int SelectedCount { get; set; }

    public double ExpectedUnits { get; set; }
    public double RequiredExpectedUnits { get; set; }
    public double TotalCost { get; set; }

    public List<SelectedDonorDto> Selected { get; set; } = new();

    /// <summary>
    /// Muc 6.6: thoi gian di chuyen cua nhung nguoi duoc chon lay tu dau -
    /// duong that (OSRM), duong chim bay, hay lan ca hai.
    /// </summary>
    public TravelTimeSource TravelTimeSource { get; set; } = TravelTimeSource.StraightLine;

    /// <summary>He so gio cao diem da nhan vao thoi gian di chuyen (1 = khong).</summary>
    public double RushHourFactor { get; set; } = 1.0;

    /// <summary>Chi co gia tri khi IsFeasible = false.</summary>
    public List<ExclusionDto> ExclusionBreakdown { get; set; } = new();
    public List<InventoryHintDto> InventoryHints { get; set; } = new();
    public string? Message { get; set; }
}

/// <summary>Nguoi hien phan hoi mot loi goi.</summary>
public sealed class RespondDto
{
    /// <summary>true = dong y den hien, false = tu choi.</summary>
    public bool Accept { get; set; }
}