using System.Security.Claims;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// HO SO TAI KHOAN - xem, sua, doi mat khau, doi anh dai dien.
//
// Dung cho MOI vai tro: dieu phoi vien, nguoi hien, quan tri vien.
// Danh tinh luon doc tu claim trong token, khong nhan qua duong dan URL.
// =====================================================================

[ApiController]
[Route("api/account")]
[Authorize]
public sealed class AccountController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly TokenService _tokens;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<AccountController> _logger;

    /// <summary>Gioi han 2 MB. Anh dai dien khong can lon hon.</summary>
    private const long MaxAvatarBytes = 2 * 1024 * 1024;

    private const string AvatarFolder = "avatars";

    public AccountController(
        AppDbContext db,
        UserManager<ApplicationUser> users,
        TokenService tokens,
        IWebHostEnvironment env,
        ILogger<AccountController> logger)
    {
        _db = db;
        _users = users;
        _tokens = tokens;
        _env = env;
        _logger = logger;
    }

    // -----------------------------------------------------------------
    [HttpGet("me")]
    public async Task<ActionResult<AccountDto>> GetMe(CancellationToken ct)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();

        var roles = await _users.GetRolesAsync(user);

        string? hospitalName = user.HospitalId is { } hid
            ? await _db.Hospitals.Where(h => h.Id == hid)
                                 .Select(h => h.Name)
                                 .FirstOrDefaultAsync(ct)
            : null;

        bool hasDonor = await _db.Donors.AnyAsync(d => d.UserId == user.Id, ct);

        return Ok(new AccountDto
        {
            UserId = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber,
            AvatarUrl = user.AvatarUrl,
            HospitalId = user.HospitalId,
            HospitalName = hospitalName,
            Roles = roles.ToList(),
            CreatedAt = user.CreatedAt,
            HasDonorProfile = hasDonor
        });
    }

    // -----------------------------------------------------------------
    [HttpPut("me")]
    public async Task<ActionResult<AccountDto>> UpdateMe(
        [FromBody] UpdateAccountDto dto, CancellationToken ct)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();

        var fullName = (dto.FullName ?? string.Empty).Trim();
        if (fullName.Length is < 2 or > 150)
            return BadRequest(new { message = "Ho ten phai tu 2 den 150 ky tu." });

        user.FullName = fullName;
        user.PhoneNumber = string.IsNullOrWhiteSpace(dto.PhoneNumber)
            ? null
            : dto.PhoneNumber.Trim();

        var result = await _users.UpdateAsync(user);
        if (!result.Succeeded)
            return BadRequest(new
            {
                message = "Khong cap nhat duoc ho so.",
                errors = result.Errors.Select(e => e.Description)
            });

        return await GetMe(ct);
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Doi mat khau. Bat buoc nhap mat khau hien tai - neu khong, ai muon
    /// may dien thoai dang mo san deu doi duoc mat khau cua chu may.
    /// </summary>
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();

        if (string.IsNullOrWhiteSpace(dto.NewPassword) || dto.NewPassword.Length < 8)
            return BadRequest(new { message = "Mat khau moi toi thieu 8 ky tu." });

        if (dto.NewPassword == dto.CurrentPassword)
            return BadRequest(new { message = "Mat khau moi phai khac mat khau cu." });

        var result = await _users.ChangePasswordAsync(
            user, dto.CurrentPassword ?? string.Empty, dto.NewPassword);

        if (!result.Succeeded)
        {
            // Identity tra ve ma PasswordMismatch khi mat khau hien tai sai
            bool wrongCurrent = result.Errors.Any(e => e.Code == "PasswordMismatch");

            return BadRequest(new
            {
                message = wrongCurrent
                    ? "Mat khau hien tai khong dung."
                    : "Mat khau moi khong hop le.",
                errors = result.Errors.Select(e => e.Description)
            });
        }

        // Huy refresh token: cac thiet bi khac phai dang nhap lai bang mat
        // khau moi. Day la diem mau chot - doi mat khau ma phien cu van song
        // thi doi mat khau khong co y nghia bao mat.
        await _tokens.RevokeRefreshTokenAsync(user);

        _logger.LogInformation("Nguoi dung {UserId} da doi mat khau", user.Id);

        return Ok(new
        {
            message = "Da doi mat khau. Cac thiet bi khac se phai dang nhap lai."
        });
    }

    // -----------------------------------------------------------------
    [HttpPost("avatar")]
    [RequestSizeLimit(MaxAvatarBytes + 8192)]
    public async Task<ActionResult<AvatarUploadedDto>> UploadAvatar(
        IFormFile file, CancellationToken ct)
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Chua chon tep anh." });

        if (file.Length > MaxAvatarBytes)
            return BadRequest(new { message = "Anh khong duoc lon hon 2 MB." });

        // Doc 12 byte dau de nhan dang dinh dang THAT SU cua tep.
        // Khong tin duoi tep hay Content-Type do may khach gui len: nguoi ta
        // doi ten mot tep .exe thanh .jpg la qua duoc kiem tra kieu do.
        var header = new byte[12];
        await using (var peek = file.OpenReadStream())
        {
            int read = await peek.ReadAsync(header.AsMemory(0, 12), ct);
            if (read < 12)
                return BadRequest(new { message = "Tep anh khong hop le." });
        }

        var extension = DetectImageExtension(header);
        if (extension is null)
            return BadRequest(new
            {
                message = "Chi chap nhan anh JPG, PNG hoac WEBP."
            });

        var folder = Path.Combine(WebRootPath(), AvatarFolder);
        Directory.CreateDirectory(folder);

        // Ten tep do MAY CHU sinh ra, khong dung ten do may khach gui len.
        // Ten tu may khach co the chua "../" de ghi de tep ngoai thu muc.
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(folder, fileName);

        await using (var stream = System.IO.File.Create(fullPath))
        {
            await file.CopyToAsync(stream, ct);
        }

        var oldAvatar = user.AvatarUrl;

        user.AvatarUrl = $"/{AvatarFolder}/{fileName}";
        var update = await _users.UpdateAsync(user);

        if (!update.Succeeded)
        {
            TryDeleteAvatarFile(user.AvatarUrl);
            return BadRequest(new { message = "Khong luu duoc anh dai dien." });
        }

        // Xoa anh cu sau khi da ghi anh moi thanh cong
        TryDeleteAvatarFile(oldAvatar);

        return Ok(new AvatarUploadedDto { AvatarUrl = user.AvatarUrl });
    }

    // -----------------------------------------------------------------
    [HttpDelete("avatar")]
    public async Task<IActionResult> DeleteAvatar()
    {
        var user = await CurrentUserAsync();
        if (user is null) return Unauthorized();

        var old = user.AvatarUrl;
        user.AvatarUrl = null;

        await _users.UpdateAsync(user);
        TryDeleteAvatarFile(old);

        return Ok(new { message = "Da xoa anh dai dien." });
    }

    // =================================================================
    private Task<ApplicationUser?> CurrentUserAsync()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id)
            ? _users.FindByIdAsync(id.ToString())
            : Task.FromResult<ApplicationUser?>(null);
    }

    /// <summary>
    /// WebRootPath co the rong neu thu muc wwwroot chua ton tai.
    /// Khi do lay theo ContentRootPath de khong bi loi duong dan rong.
    /// </summary>
    private string WebRootPath()
        => string.IsNullOrEmpty(_env.WebRootPath)
            ? Path.Combine(_env.ContentRootPath, "wwwroot")
            : _env.WebRootPath;

    /// <summary>Nhan dang dinh dang anh qua chu ky byte dau tep.</summary>
    private static string? DetectImageExtension(byte[] h)
    {
        // JPEG: FF D8 FF
        if (h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return ".jpg";

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47)
            return ".png";

        // WEBP: "RIFF" ... "WEBP"
        if (h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' &&
            h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P')
            return ".webp";

        return null;
    }

    private void TryDeleteAvatarFile(string? relativeUrl)
    {
        if (string.IsNullOrWhiteSpace(relativeUrl)) return;

        try
        {
            var name = Path.GetFileName(relativeUrl);
            var path = Path.Combine(WebRootPath(), AvatarFolder, name);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch (Exception e)
        {
            // Xoa that bai khong duoc lam hong ca thao tac. Anh thua nam lai
            // tren dia thi khong anh huong gi den nguoi dung.
            _logger.LogWarning(e, "Khong xoa duoc anh cu {Url}", relativeUrl);
        }
    }
}