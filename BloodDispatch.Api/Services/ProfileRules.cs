using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Api.Services;

/// <summary>
/// Kiem du lieu nguoi dung gui len, dung chung cho dang ky / sua ho so / tao
/// yeu cau mau. Gioi han do dai va do lon khop voi cot trong CSDL: SQL Server
/// tu choi du lieu vuot cot va ung dung chi thay loi 500, trong khi CSDL bo
/// nho dung khi kiem thu thi cho qua.
/// </summary>
public static class ProfileRules
{
    public const int MinNameLength = 2;
    public const int MaxNameLength = 150;      // AspNetUsers.FullName
    public const int MaxAddressLength = 300;   // Donors.AddressText
    public const decimal MaxWeightKg = 300;    // Donors.WeightKg la decimal(5,2)

    /// <summary>
    /// Viet theo chieu "phai nam trong" chu khong phai "nho hon ... hoac lon
    /// hon": NaN so sanh gi cung sai nen se lot qua cach viet thu hai.
    /// </summary>
    public static bool InVietnam(double latitude, double longitude) =>
        latitude is >= 8 and <= 24 && longitude is >= 102 and <= 110;

    /// <summary>Loi ho ten (null = hop le).</summary>
    public static string? NameProblem(string? name) =>
        (name ?? string.Empty).Trim().Length is >= MinNameLength and <= MaxNameLength
            ? null
            : $"Họ tên phải từ {MinNameLength} đến {MaxNameLength} ký tự.";

    /// <summary>
    /// Thieu truong nhom mau trong JSON thi enum mang gia tri 0, gui so la thi
    /// mang dung so do - ca hai deu khong phai nhom mau nao. Phai chan ngay,
    /// khong duoc luu roi dem di ghep mau.
    /// </summary>
    public static string? BloodProblem(BloodGroup group, RhFactor rh) =>
        Enum.IsDefined(group) && Enum.IsDefined(rh) ? null : "Nhóm máu không hợp lệ.";

    /// <summary>
    /// Dia chi thuong do dich vu ban do dien ho, nguoi dung khong sua duoc tung
    /// chu: dai qua thi cat bot thay vi bat loi. Vi tri that nam o toa do.
    /// </summary>
    public static string CleanAddress(string? address)
    {
        var text = (address ?? string.Empty).Trim();
        return text.Length <= MaxAddressLength ? text : text[..MaxAddressLength].TrimEnd();
    }
}
