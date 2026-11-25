namespace BloodDispatch.Api.Services;

// =====================================================================
// TU KHAI SUC KHOE NHANH TRUOC KHI NHAN LOI
//
// Nguoi hien bam "Dong y" phai tra loi vai cau Co/Khong. Tra loi "Co"
// bat ky cau nao -> KHONG nen den: loi goi duoc ghi la HealthDeferred,
// nguoi hien duoc tam hoan (Donor.DeferredUntil) va bo giai se khong
// chon ho cho toi het thoi gian hoan.
//
// NGUON: Thong tu 26/2013/TT-BYT huong dan hoat dong truyen mau
//   - Dieu 5: cac truong hop tri hoan hien mau (12 thang, 6 thang,
//             4 tuan, 7 ngay)
//   - Dieu 4 khoan 2 diem c: khong mang thai vao thoi diem dang ky
// Noi dung cau hoi la DIEN DAT LAI bang loi thuong cho de doc, khong phai
// trich nguyen van; danh sach benh lay theo Dieu 5. Phieu khai chinh thuc
// (Phu luc 2 cua Thong tu) va kham sang loc tai benh vien van bat buoc -
// buoc nay chi loc so bo de nguoi khong du dieu kien khoi di mot chuyen.
//
// Danh sach cau hoi o MAY CHU de thoi gian hoan duoc ap dung o may chu,
// ung dung chi hien thi.
// =====================================================================

public sealed record HealthQuestion(
    string Id,
    string Text,
    /// <summary>So ngay tam hoan khi tra loi "Co". Null = khong tinh duoc
    /// (vd. mang thai) -> tat trang thai san sang, nguoi hien tu bat lai.</summary>
    int? DeferralDays,
    string LegalReference);

public static class HealthScreening
{
    public static readonly IReadOnlyList<HealthQuestion> Questions = new HealthQuestion[]
    {
        new("cold-7d",
            "Trong 7 ngày qua, bạn có bị cúm, cảm lạnh, viêm họng, đau nửa đầu, "
            + "hoặc vừa tiêm một loại vắc xin không?",
            7,
            "Thông tư 26/2013/TT-BYT, Điều 5, khoản 4"),

        new("infection-4w",
            "Trong 4 tuần qua, bạn có vừa khỏi một trong các bệnh: viêm dạ dày ruột, "
            + "viêm đường tiết niệu, nhiễm trùng da, viêm phế quản, viêm phổi, sởi, "
            + "ho gà, quai bị, sốt xuất huyết, kiết lỵ, rubella, tả; hoặc vừa tiêm "
            + "vắc xin sởi, rubella, thương hàn, tả, quai bị, thủy đậu, BCG không?",
            28,
            "Thông tư 26/2013/TT-BYT, Điều 5, khoản 3"),

        new("risk-6m",
            "Trong 6 tháng qua, bạn có xăm hình, xỏ khuyên, tiếp xúc với máu của "
            + "người có nguy cơ hoặc mắc bệnh lây qua đường máu; hoặc vừa khỏi "
            + "thương hàn, nhiễm trùng huyết, bị rắn cắn, viêm tắc động mạch hoặc "
            + "tĩnh mạch, viêm tủy xương, viêm tụy không?",
            182,
            "Thông tư 26/2013/TT-BYT, Điều 5, khoản 2"),

        new("major-12m",
            "Trong 12 tháng qua, bạn có phẫu thuật; vừa khỏi sốt rét, giang mai, "
            + "lao, uốn ván, viêm não, viêm màng não; tiêm phòng dại sau khi bị "
            + "động vật cắn; được truyền máu hoặc chế phẩm máu; hoặc sinh con, "
            + "chấm dứt thai kỳ không?",
            365,
            "Thông tư 26/2013/TT-BYT, Điều 5, khoản 1"),

        new("pregnant",
            "Hiện bạn có đang mang thai không? (nam giới chọn Không)",
            null,
            "Thông tư 26/2013/TT-BYT, Điều 4, khoản 2, điểm c"),
    };

    /// <summary>Ket qua danh gia cau tra loi.</summary>
    public sealed record Result(bool Passed, int? DeferralDays, bool TurnOffAvailability);

    /// <param name="yesIds">Ma cac cau nguoi hien tra loi "Co".</param>
    public static Result Evaluate(IEnumerable<string> yesIds)
    {
        var yes = Questions.Where(q => yesIds.Contains(q.Id)).ToList();
        if (yes.Count == 0) return new Result(true, null, false);

        int? days = yes.Where(q => q.DeferralDays is not null)
                       .Select(q => q.DeferralDays!.Value)
                       .DefaultIfEmpty()
                       .Max();

        return new Result(
            Passed: false,
            DeferralDays: days > 0 ? days : null,
            TurnOffAvailability: yes.Any(q => q.DeferralDays is null));
    }
}