namespace BloodDispatch.Api.Dtos;

// =====================================================================
// QUEN MAT KHAU
//   Buoc 1  ForgotPasswordDto  -> may chu gui ma 6 so vao email
//   Buoc 2  ResetPasswordDto   -> nhap ma + mat khau moi
// =====================================================================

public sealed class ForgotPasswordDto
{
    public string Email { get; set; } = string.Empty;
}

public sealed class ResetPasswordDto
{
    public string Email { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}