using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cua luong xac thuc.
// =====================================================================

/// <summary>Dang ky tai khoan nguoi hien. Tao mot luc ca AspNetUsers va Donors.</summary>
public sealed class RegisterDto
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;

    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }
    public DateOnly DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public decimal WeightKg { get; set; }

    /// <summary>Vi do, vi du 10.7553 cho khu vuc Quan 5 TP.HCM.</summary>
    public double Latitude { get; set; }
    /// <summary>Kinh do, vi du 106.6600.</summary>
    public double Longitude { get; set; }

    public string AddressText { get; set; } = string.Empty;

    /// <summary>
    /// Dong y cho benh vien goi / SMS / Zalo truc tiep khi chua tra loi loi
    /// goi trong app. Mac dinh false: phai tu tay bat (dong y ro rang).
    /// </summary>
    public bool AllowDirectContact { get; set; }
}

public sealed class LoginDto
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public sealed class RefreshDto
{
    public Guid UserId { get; set; }
    public string RefreshToken { get; set; } = string.Empty;
}

/// <summary>Cap token tra ve sau khi dang nhap thanh cong.</summary>
public sealed class AuthResultDto
{
    public Guid UserId { get; set; }
    public Guid? DonorId { get; set; }

    /// <summary>Benh vien ma dieu phoi vien truc thuoc. Null voi nguoi hien.</summary>
    public Guid? HospitalId { get; set; }
    public string? HospitalName { get; set; }

    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = new();

    public string AccessToken { get; set; } = string.Empty;
    public DateTimeOffset AccessTokenExpiresAt { get; set; }

    public string RefreshToken { get; set; } = string.Empty;
}

/// <summary>Ho so nguoi hien dang dang nhap.</summary>
public sealed class DonorProfileDto
{
    public Guid DonorId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string BloodGroupText { get; set; } = string.Empty;
    public int Age { get; set; }
    public decimal WeightKg { get; set; }
    public string AddressText { get; set; } = string.Empty;

    public bool IsAvailable { get; set; }
    public bool HealthEligible { get; set; }

    public DateOnly? LastDonationDate { get; set; }
    public int TotalDonations { get; set; }

    /// <summary>
    /// Ngay som nhat duoc hien lai: 84 ngay sau mau toan phan / hong cau,
    /// 14 ngay sau gan tach tieu cau / huyet tuong (TT26 Dieu 6, muc 6.4).
    /// </summary>
    public DateOnly? NextEligibleDate { get; set; }
    public bool EligibleNow { get; set; }

    public int CallsReceivedLast30Days { get; set; }

    /// <summary>Vi do nha, chi dung lam diem xuat phat khi ve duong di tren ung dung.</summary>
    public double? Latitude { get; set; }
    /// <summary>Kinh do nha.</summary>
    public double? Longitude { get; set; }

    /// <summary>Da dong y cho benh vien lien he truc tiep (goi / SMS / Zalo).</summary>
    public bool AllowDirectContact { get; set; }
    public DateTimeOffset? DirectContactConsentAt { get; set; }

    // ---- Tinh nang B ----

    /// <summary>Nhom mau da duoc benh vien xet nghiem xac minh; false = tu khai.</summary>
    public bool BloodGroupVerified { get; set; }
    public DateTimeOffset? BloodGroupVerifiedAt { get; set; }
    public string? BloodGroupVerifiedHospitalName { get; set; }

    /// <summary>
    /// Nhom mau nguoi hien da khai truoc khi xet nghiem cho ket qua KHAC (vi du
    /// khai O+, xet nghiem A+). Null = khop hoac chua xet nghiem.
    /// </summary>
    public string? DeclaredBloodGroupText { get; set; }
}

public sealed class AvailabilityDto
{
    public bool IsAvailable { get; set; }
}

public sealed class DirectContactConsentDto
{
    public bool Allow { get; set; }
}

public sealed class RegisterDeviceDto
{
    public string FcmToken { get; set; } = string.Empty;
    public string Platform { get; set; } = "android";
}