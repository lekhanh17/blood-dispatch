namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cho viec nguoi hien tu huy sau khi da nhan loi.
// =====================================================================

/// <summary>Than yeu cau POST /api/calls/{id}/cancel.</summary>
public sealed class CancelCallRequestDto
{
    /// <summary>Ma ly do lay tu GET /api/calls/cancel-reasons (vd. "Traffic").</summary>
    public string? Reason { get; set; }
}

/// <summary>Mot ly do huy de ung dung hien thanh nut chon.</summary>
public sealed class CancelReasonDto
{
    public string Code { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}
