namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cua man hinh ho so tai khoan.
//
// Tach khoi DonorProfileDto: ho so NGUOI HIEN doc tu bang Donors va mang
// thong tin y te; ho so TAI KHOAN doc tu AspNetUsers va mang danh tinh
// dang nhap. Mot dieu phoi vien thuan tuy khong he co ban ghi Donor nao,
// nen khong the dung chung mot DTO.
// =====================================================================

/// <summary>Ho so tai khoan dang dang nhap.</summary>
public sealed class AccountDto
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }

    /// <summary>Duong dan tuong doi, vi du "/avatars/abc.jpg". Null neu chua dat anh.</summary>
    public string? AvatarUrl { get; set; }

    public Guid? HospitalId { get; set; }
    public string? HospitalName { get; set; }

    public List<string> Roles { get; set; } = new();
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Tai khoan nay co kem ho so nguoi hien hay khong.</summary>
    public bool HasDonorProfile { get; set; }
}

public sealed class UpdateAccountDto
{
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
}

public sealed class ChangePasswordDto
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class AvatarUploadedDto
{
    public string AvatarUrl { get; set; } = string.Empty;
}