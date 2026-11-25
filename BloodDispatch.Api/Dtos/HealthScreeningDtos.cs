namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO tu khai suc khoe truoc khi nhan loi.
// =====================================================================

public sealed class HealthQuestionDto
{
    public string Id { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>So ngay tam hoan neu tra loi "Co". Null = khong xac dinh.</summary>
    public int? DeferralDays { get; set; }

    /// <summary>Can cu phap ly, hien duoi cau hoi.</summary>
    public string LegalReference { get; set; } = string.Empty;
}

/// <summary>Nguoi hien phan hoi loi goi.</summary>
public sealed class RespondRequestDto
{
    public bool Accept { get; set; }

    /// <summary>
    /// Ma cac cau tu khai tra loi "Co". BAT BUOC gui khi Accept = true
    /// (gui danh sach rong neu tra loi "Khong" het). Bo qua khi tu choi.
    /// </summary>
    public List<string>? HealthYes { get; set; }
}