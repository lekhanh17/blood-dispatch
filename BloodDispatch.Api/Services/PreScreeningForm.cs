using System.Text.Json;

namespace BloodDispatch.Api.Services;

// =====================================================================
// PHIEU KHAI TRUOC TREN DUONG DEN (muc 6.9 - rut ngan kham sang loc)
//
// Van de: o ca Cho Ray trong bao cao, nguoi hien den noi moi bat dau dien
// phieu va hoi lai tung cau, mat thoi gian dung luc gap nhat. Nguoi hien
// da nhan loi co the khai truoc mot vai muc ngan; nhan vien quet ma QR la
// thay ngay, chi con kham lam sang va xet nghiem.
//
// NGUON: Thong tu 26/2013/TT-BYT, Phu luc 2 "Mau bang hoi tinh trang suc
// khoe nguoi hien mau", phan II:
//   - muc 1: cam giac ban than ve suc khoe hien tai;
//   - muc 2: hoat dong nang, tap luyen nang (dien dat lai, khong trich
//            nguyen van - chua doc duoc ban goc day du cua muc nay);
//   - danh sach "cac bieu hien bat thuong benh ly" lay dung theo Phu luc 2.
// Cac cau ve thoi gian tri hoan (Dieu 5) da duoc hoi luc nhan loi
// (HealthScreening), khong hoi lai o day.
//
// Day KHONG phai phieu chinh thuc: nguoi hien van ky phieu theo Phu luc 2
// tai benh vien. Bo cau hoi de o MAY CHU de sua noi dung khong can phat
// hanh lai ung dung.
// =====================================================================

/// <summary>Mot lua chon tra loi.</summary>
/// <param name="Concerning">Chon lua chon nay -> phieu "can luu y".</param>
/// <param name="Exclusive">Lua chon "khong co gi" cua cau nhieu lua chon:
/// khong duoc chon cung lua chon khac.</param>
public sealed record PreScreeningOption(
    string Code, string Text, bool Concerning = false, bool Exclusive = false);

public enum PreScreeningKind
{
    /// <summary>Chon dung mot.</summary>
    Single,

    /// <summary>Chon it nhat mot. Muon tra loi "khong co" phai chon lua chon
    /// Exclusive - de phan biet "khong co" voi "bo qua chua tra loi".</summary>
    Multiple
}

public sealed record PreScreeningQuestion(
    string Id,
    string Text,
    PreScreeningKind Kind,
    IReadOnlyList<PreScreeningOption> Options);

/// <summary>Mot dong tren man hinh nhan vien: cau hoi, cau tra loi, co can luu y.</summary>
public sealed record PreScreeningLine(string Question, string Answer, bool Concerning);

public static class PreScreeningForm
{
    /// <summary>Doi khi sua cau hoi, de phieu cu van doc duoc dung phien ban.</summary>
    public const string Version = "pl2-v1";

    public const string FeelNowId = "feel-now";
    public const string HeavyActivityId = "heavy-24h";
    public const string SymptomsId = "symptoms";

    public static readonly IReadOnlyList<PreScreeningQuestion> Questions = new[]
    {
        new PreScreeningQuestion(
            FeelNowId,
            "Lúc này bạn cảm thấy sức khỏe của mình thế nào?",
            PreScreeningKind.Single,
            new[]
            {
                new PreScreeningOption("good", "Khỏe, như mọi ngày"),
                new PreScreeningOption("tired", "Hơi mệt", Concerning: true),
                new PreScreeningOption("unwell", "Không khỏe", Concerning: true)
            }),

        new PreScreeningQuestion(
            HeavyActivityId,
            "Trong 24 giờ qua, bạn có thức khuya, làm việc nặng hoặc tập luyện nặng không?",
            PreScreeningKind.Single,
            new[]
            {
                new PreScreeningOption("no", "Không"),
                new PreScreeningOption("yes", "Có", Concerning: true)
            }),

        new PreScreeningQuestion(
            SymptomsId,
            "Gần đây bạn có biểu hiện nào dưới đây không?",
            PreScreeningKind.Multiple,
            new[]
            {
                new PreScreeningOption("weight-loss", "Sụt cân không rõ lý do", Concerning: true),
                new PreScreeningOption("night-sweats", "Ra mồ hôi trộm", Concerning: true),
                new PreScreeningOption("lump", "Xuất hiện u, bướu trên da hoặc niêm mạc", Concerning: true),
                new PreScreeningOption("lymph", "Hạch to kéo dài trên 1 tháng", Concerning: true),
                new PreScreeningOption("digestive", "Rối loạn tiêu hóa", Concerning: true),
                new PreScreeningOption("fever", "Sốt trên 37,5°C kéo dài trên 10 ngày", Concerning: true),
                new PreScreeningOption("none", "Không có biểu hiện nào ở trên", Exclusive: true)
            })
    };

    /// <summary>
    /// Noi dung nguoi hien dong y. KHONG tich san: nguoi hien phai tu tich.
    /// Du lieu suc khoe la du lieu ca nhan nhay cam, can su dong y ro rang
    /// truoc khi chia se cho benh vien.
    /// </summary>
    public const string ConsentText =
        "Tôi xác nhận các câu trả lời trên là trung thực và đồng ý để nhân viên "
        + "bệnh viện tiếp nhận xem phiếu này. Phiếu tự xóa sau khi ca hiến máu kết thúc.";

    /// <summary>Cam doan nguoi hien se ky tai benh vien (Phu luc 2, phan II muc 10) - chi de doc truoc.</summary>
    public static readonly IReadOnlyList<string> OfficialCommitments = new[]
    {
        "Hiểu và trả lời trung thực các câu hỏi",
        "Không hiến máu nếu tự thấy có nguy cơ lây truyền bệnh cho người khác",
        "Cảm thấy thật sự khỏe mạnh",
        "Tình nguyện hiến máu",
        "Sau khi hiến, nếu phát hiện bản thân có nguy cơ lây bệnh cho người được truyền, "
            + "báo ngay cho cơ sở tiếp nhận máu"
    };

    public const string Source =
        "Thông tư 26/2013/TT-BYT, Phụ lục 2 (diễn đạt lại). "
        + "Bạn vẫn ký phiếu chính thức tại bệnh viện.";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    // -----------------------------------------------------------------
    /// <summary>
    /// Kiem tra cau tra loi. Tra ve thong bao loi (khong dau, nhu cac loi
    /// khac cua may chu), hoac null neu hop le. Moi cau phai duoc tra loi,
    /// ma cau hoi/lua chon phai co that, khong co cau hoi la.
    /// </summary>
    public static string? Validate(IReadOnlyDictionary<string, List<string>>? answers)
    {
        if (answers is null || answers.Count == 0)
            return "Hay tra loi cac cau hoi trong phieu.";

        foreach (var key in answers.Keys)
            if (Questions.All(q => q.Id != key))
                return "Phieu co cau hoi khong hop le.";

        foreach (var q in Questions)
        {
            if (!answers.TryGetValue(q.Id, out var picked) || picked is null || picked.Count == 0)
                return "Hay tra loi day du cac cau hoi trong phieu.";

            if (picked.Distinct().Count() != picked.Count)
                return "Phieu co lua chon bi lap.";

            foreach (var code in picked)
                if (q.Options.All(o => o.Code != code))
                    return "Phieu co cau tra loi khong hop le.";

            if (q.Kind == PreScreeningKind.Single && picked.Count != 1)
                return "Cau hoi nay chi duoc chon mot dap an.";

            bool hasExclusive = q.Options.Any(o => o.Exclusive && picked.Contains(o.Code));
            if (hasExclusive && picked.Count > 1)
                return "Khong the vua chon 'khong co' vua chon bieu hien khac.";
        }

        return null;
    }

    /// <summary>Co lua chon nao can luu y khong. Goi sau Validate.</summary>
    public static bool IsFlagged(IReadOnlyDictionary<string, List<string>> answers) =>
        Questions.Any(q =>
            answers.TryGetValue(q.Id, out var picked)
            && q.Options.Any(o => o.Concerning && picked.Contains(o.Code)));

    /// <summary>Luu theo thu tu cau hoi, chi giu ma cau hoi va ma lua chon.</summary>
    public static string ToJson(IReadOnlyDictionary<string, List<string>> answers)
    {
        var ordered = Questions
            .Where(q => answers.ContainsKey(q.Id))
            .ToDictionary(q => q.Id, q => answers[q.Id]);
        return JsonSerializer.Serialize(ordered, Json);
    }

    public static Dictionary<string, List<string>> FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json, Json) ?? new();
        }
        catch (JsonException)
        {
            // Phieu hong khong duoc lam sap man hinh quet QR - coi nhu chua khai.
            return new();
        }
    }

    /// <summary>
    /// Doi cau tra loi da luu thanh cac dong de nhan vien doc. Ma khong con
    /// trong bo cau hoi hien tai (phieu cu) van hien ra duoi dang ma, khong
    /// bi an di.
    /// </summary>
    public static IReadOnlyList<PreScreeningLine> Describe(string? json)
    {
        var answers = FromJson(json);
        var lines = new List<PreScreeningLine>();

        foreach (var q in Questions)
        {
            if (!answers.TryGetValue(q.Id, out var picked) || picked is null) continue;

            var texts = picked.Select(code =>
                q.Options.FirstOrDefault(o => o.Code == code)?.Text ?? code);
            bool concerning = q.Options.Any(o => o.Concerning && picked.Contains(o.Code));

            lines.Add(new PreScreeningLine(q.Text, string.Join("; ", texts), concerning));
        }

        foreach (var (key, picked) in answers.Where(a => Questions.All(q => q.Id != a.Key)))
            lines.Add(new PreScreeningLine(key, string.Join("; ", picked ?? new()), false));

        return lines;
    }
}
