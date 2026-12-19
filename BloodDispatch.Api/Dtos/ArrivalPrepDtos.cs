namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO chuan bi den benh vien (muc 6.9): phieu khai truoc va gio den du kien.
// =====================================================================

public sealed class PreScreeningOptionDto
{
    public string Code { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>Lua chon "khong co gi" - chon no thi bo chon cac lua chon khac.</summary>
    public bool Exclusive { get; set; }
}

public sealed class PreScreeningQuestionDto
{
    public string Id { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>"Single" hoac "Multiple".</summary>
    public string Kind { get; set; } = string.Empty;

    public List<PreScreeningOptionDto> Options { get; set; } = new();
}

/// <summary>Bo cau hoi gui cho ung dung. Khong gui co "Concerning" de nguoi hien khong tra loi theo dap an.</summary>
public sealed class PreScreeningFormDto
{
    public string Version { get; set; } = string.Empty;
    public List<PreScreeningQuestionDto> Questions { get; set; } = new();
    public string ConsentText { get; set; } = string.Empty;
    public List<string> OfficialCommitments { get; set; } = new();
    public string Source { get; set; } = string.Empty;
}

public sealed class PreScreeningSubmitDto
{
    /// <summary>Ma cau hoi -> cac ma lua chon.</summary>
    public Dictionary<string, List<string>>? Answers { get; set; }

    /// <summary>Phai la true. Ung dung khong duoc tich san.</summary>
    public bool Consent { get; set; }
}

public sealed class PreScreeningResultDto
{
    public bool Flagged { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset SubmittedAt { get; set; }
}

/// <summary>Phieu da khai cua chinh nguoi hien - de mo lai va sua.</summary>
public sealed class MyPreScreeningDto
{
    public string FormVersion { get; set; } = string.Empty;
    public Dictionary<string, List<string>> Answers { get; set; } = new();
    public DateTimeOffset SubmittedAt { get; set; }
}

public sealed class SetEtaRequestDto
{
    /// <summary>So phut nua se den, 1 - 240.</summary>
    public int Minutes { get; set; }
}

public sealed class EtaResultDto
{
    public DateTimeOffset EtaAt { get; set; }

    /// <summary>Gio den bao muon hon han chot cua yeu cau.</summary>
    public bool AfterDeadline { get; set; }
}

/// <summary>Phieu khai truoc hien cho nhan vien tiep nhan.</summary>
public sealed class PreScreeningStaffViewDto
{
    public DateTimeOffset SubmittedAt { get; set; }
    public bool Flagged { get; set; }
    public List<PreScreeningLineDto> Lines { get; set; } = new();
}

public sealed class PreScreeningLineDto
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public bool Concerning { get; set; }
}
