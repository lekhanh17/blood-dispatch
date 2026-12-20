namespace BloodDispatch.Api.Services;

// =====================================================================
// LY DO NGUOI HIEN TU HUY SAU KHI DA NHAN LOI
//
// Danh sach nam o may chu (giong bo cau hoi tu khai suc khoe): ung dung
// tai ve de hien thi, may chu kiem tra ma gui len. Them ly do moi chi
// can sua o day, khong phai phat hanh lai ung dung.
//
// Co tinh KHONG co o nhap chu tu do: nguoi hien dang voi, chon mot nut la
// nhanh nhat; va khong de thong tin suc khoe chi tiet lot vao co so du
// lieu (Luat Bao ve du lieu ca nhan 91/2025 xep suc khoe vao du lieu nhay
// cam). "Khong khoe" chi la mot ma chung, khong ghi trieu chung.
// =====================================================================

public static class CallCancelReasons
{
    public sealed record Reason(string Code, string Text);

    public static readonly IReadOnlyList<Reason> All = new[]
    {
        new Reason("Busy", "Kẹt việc đột xuất"),
        new Reason("Unwell", "Cảm thấy không khỏe"),
        new Reason("Traffic", "Không kịp đến (kẹt xe, đường xa)"),
        new Reason("Other", "Lý do khác")
    };

    private static readonly Dictionary<string, string> TextByCode =
        All.ToDictionary(r => r.Code, r => r.Text, StringComparer.OrdinalIgnoreCase);

    /// <summary>Ma hop le hay khong (khong phan biet hoa thuong).</summary>
    public static bool IsValid(string? code) =>
        !string.IsNullOrWhiteSpace(code) && TextByCode.ContainsKey(code.Trim());

    /// <summary>
    /// Dua ma ve dang chuan ("busy" -> "Busy") truoc khi luu, de thong ke
    /// theo ly do khong bi tach doi vi khac hoa thuong.
    /// </summary>
    public static string Normalize(string code) =>
        All.First(r => string.Equals(r.Code, code.Trim(), StringComparison.OrdinalIgnoreCase)).Code;

    /// <summary>Chu hien thi cho dieu phoi vien. Ma la (du lieu cu) thi tra nguyen ma.</summary>
    public static string? Describe(string? code) =>
        code is null ? null : TextByCode.GetValueOrDefault(code, code);
}
