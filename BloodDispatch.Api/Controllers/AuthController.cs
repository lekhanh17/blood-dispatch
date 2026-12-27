using System.Collections.Concurrent;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// DANG KY - DANG NHAP - XOAY TOKEN - QUEN MAT KHAU
//
// Identity chay o che do CHI JWT: khong cookie, khong Razor Pages,
// vi day la backend cho ung dung di dong.
// =====================================================================

[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public sealed class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly TokenService _tokens;
    private readonly IMailSender _mail;
    private readonly ILogger<AuthController> _logger;

    /// <summary>
    /// SRID 4326 la he toa do WGS84 - he ma GPS va Google Maps dung.
    /// Phai khop voi SRID cua du lieu seed, neu khong moi phep tinh
    /// khoang cach deu sai.
    /// </summary>
    private static readonly GeometryFactory Geo =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    /// <summary>Muc dich cua ma 6 so - tach biet voi ma dung cho viec khac.</summary>
    private const string ResetPurpose = "ResetPasswordCode";

    /// <summary>Khoang cach toi thieu giua hai lan gui ma cho cung mot email.</summary>
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Lan gui ma gan nhat theo email. Luu trong bo nho la du cho do an:
    /// khoi dong lai may chu thi mat, chi anh huong gioi han gui lai.
    /// </summary>
    private static readonly ConcurrentDictionary<string, DateTimeOffset> LastCodeSent = new();

    public AuthController(
        AppDbContext db,
        UserManager<ApplicationUser> users,
        TokenService tokens,
        IMailSender mail,
        ILogger<AuthController> logger)
    {
        _db = db;
        _users = users;
        _tokens = tokens;
        _mail = mail;
        _logger = logger;
    }

    // -----------------------------------------------------------------
    /// <summary>Dang ky tai khoan nguoi hien.</summary>
    [HttpPost("register")]
    public async Task<ActionResult<AuthResultDto>> Register(
        [FromBody] RegisterDto dto, CancellationToken ct)
    {
        // Kiem dau vao truoc khi dung toi CSDL.
        if (ProfileRules.NameProblem(dto.FullName) is { } nameProblem)
            return BadRequest(new { message = nameProblem });
        if (ProfileRules.BloodProblem(dto.BloodGroup, dto.RhFactor) is { } bloodProblem)
            return BadRequest(new { message = bloodProblem });
        if (!Enum.IsDefined(dto.Gender))
            return BadRequest(new { message = "Giới tính không hợp lệ." });

        if (await _users.FindByEmailAsync(dto.Email) is not null)
            return Conflict(new { message = "Email này đã được đăng ký." });

        var today = DateOnly.FromDateTime(DateTime.Today);
        int age = today.Year - dto.DateOfBirth.Year;
        if (dto.DateOfBirth.AddYears(age) > today) age--;

        if (age is < 18 or > 60)
            return BadRequest(new { message = "Người hiến máu phải từ 18 đến 60 tuổi." });

        // Cung nguong voi rang buoc C4 cua bo giai: nu 42 kg, nam 45 kg.
        decimal minWeight = new SolverOptions().MinWeightFor(dto.Gender);
        if (dto.WeightKg < minWeight)
            return BadRequest(new { message = $"Cân nặng tối thiểu là {minWeight:0} kg." });
        if (dto.WeightKg > ProfileRules.MaxWeightKg)
            return BadRequest(new { message = $"Cân nặng tối đa là {ProfileRules.MaxWeightKg:0} kg." });

        if (!ProfileRules.InVietnam(dto.Latitude, dto.Longitude))
            return BadRequest(new { message = "Tọa độ không nằm trong lãnh thổ Việt Nam." });

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = dto.Email,
            Email = dto.Email,
            PhoneNumber = dto.PhoneNumber,
            FullName = dto.FullName.Trim(),
            CreatedAt = DateTimeOffset.Now
        };

        // Tai khoan va ho so nguoi hien phai cung song cung chet.
        // Tao duoc AspNetUsers ma that bai o Donors se de lai mot tai khoan
        // dang nhap duoc nhung khong co ho so - trang thai hong, kho phat hien.
        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var created = await _users.CreateAsync(user, dto.Password);
        if (!created.Succeeded)
        {
            await tx.RollbackAsync(ct);
            return BadRequest(new
            {
                message = "Không tạo được tài khoản.",
                errors = created.Errors.Select(e => e.Description)
            });
        }

        await _users.AddToRoleAsync(user, "Donor");

        var donor = new Donor
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            BloodGroup = dto.BloodGroup,
            RhFactor = dto.RhFactor,
            DateOfBirth = dto.DateOfBirth,
            Gender = dto.Gender,
            WeightKg = dto.WeightKg,
            Location = Geo.CreatePoint(new Coordinate(dto.Longitude, dto.Latitude)),
            AddressText = ProfileRules.CleanAddress(dto.AddressText),
            IsAvailable = true,
            HealthEligible = true,
            LastDonationDate = null,
            // Chi ghi thoi diem khi nguoi dung TU bat o form dang ky.
            DirectContactConsentAt = dto.AllowDirectContact ? DateTimeOffset.Now : null,
            CreatedAt = DateTimeOffset.Now,
            UpdatedAt = DateTimeOffset.Now
        };

        _db.Donors.Add(donor);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Ok(await BuildAuthResultAsync(user, donor.Id));
    }

    // -----------------------------------------------------------------
    [HttpPost("login")]
    public async Task<ActionResult<AuthResultDto>> Login(
        [FromBody] LoginDto dto, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(dto.Email);

        // Cung mot thong bao cho ca hai truong hop sai email va sai mat khau.
        // Noi ro "email khong ton tai" la giup ke tan cong do duoc tai khoan nao co that.
        const string wrong = "Email hoặc mật khẩu không đúng.";
        const string locked = "Nhập sai quá nhiều lần. Vui lòng thử lại sau 15 phút.";

        if (user is null) return Unauthorized(new { message = wrong });

        // Kiem khoa TRUOC khi kiem mat khau: dang bi khoa thi thu dung hay sai
        // deu nhu nhau, ke do mat khau khong biet duoc minh da doan trung.
        if (await _users.IsLockedOutAsync(user)) return Unauthorized(new { message = locked });

        if (!await _users.CheckPasswordAsync(user, dto.Password))
        {
            // UserManager.CheckPasswordAsync KHONG tu dem (SignInManager moi
            // dem). Khong goi dong nay thi cau hinh Lockout trong Program.cs vo
            // tac dung va doan mat khau duoc khong gioi han.
            await _users.AccessFailedAsync(user);
            return Unauthorized(new { message = await _users.IsLockedOutAsync(user) ? locked : wrong });
        }

        if (user.AccessFailedCount > 0) await _users.ResetAccessFailedCountAsync(user);

        var donorId = await _db.Donors
            .Where(d => d.UserId == user.Id)
            .Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(ct);

        return Ok(await BuildAuthResultAsync(user, donorId));
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Doi refresh token lay cap token moi. Refresh token cu bi huy ngay
    /// - day goi la xoay vong, de token bi danh cap chi dung duoc mot lan.
    /// </summary>
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResultDto>> Refresh(
        [FromBody] RefreshDto dto, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(dto.UserId.ToString());
        if (user is null)
            return Unauthorized(new { message = "Phiên đăng nhập không hợp lệ." });

        if (!await _tokens.ValidateRefreshTokenAsync(user, dto.RefreshToken))
            return Unauthorized(new { message = "Refresh token không hợp lệ hoặc đã hết hạn." });

        var donorId = await _db.Donors
            .Where(d => d.UserId == user.Id)
            .Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(ct);

        return Ok(await BuildAuthResultAsync(user, donorId));
    }

    // -----------------------------------------------------------------
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var user = await _users.GetUserAsync(User);
        if (user is not null) await _tokens.RevokeRefreshTokenAsync(user);

        return Ok(new { message = "Đã đăng xuất." });
    }

    // =================================================================
    // QUEN MAT KHAU
    //
    // Ma 6 so sinh bang EmailTokenProvider co san cua Identity (TOTP dua
    // tren security stamp):
    //   - Khong can bang moi, khong luu ma xuong co so du lieu
    //   - Tu het han sau vai phut
    //   - Doi mat khau xong security stamp doi -> ma cu vo hieu ngay
    //
    // Chong do ma: moi lan nhap sai tinh la mot lan dang nhap that bai
    // (AccessFailedAsync). Sai 5 lan -> khoa 15 phut theo cau hinh Lockout
    // trong Program.cs. 6 so co 1 trieu kha nang, 5 lan thu la vo nghia.
    // =================================================================

    /// <summary>
    /// Buoc 1: gui ma vao email. Luon tra cung mot cau tra loi du email
    /// co ton tai hay khong, de khong ai dung endpoint nay do duoc email
    /// nao da dang ky.
    /// </summary>
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordDto dto, CancellationToken ct)
    {
        var generic = Ok(new
        {
            message = "Nếu email này đã đăng ký, mã xác nhận đã được gửi. Vui lòng kiểm tra hộp thư."
        });

        var email = (dto.Email ?? string.Empty).Trim();
        if (email.Length == 0) return generic;

        var user = await _users.FindByEmailAsync(email);
        if (user is null) return generic;

        // Chong spam: moi email toi da mot ma moi 60 giay
        var key = user.Id.ToString();
        var now = DateTimeOffset.Now;
        if (LastCodeSent.TryGetValue(key, out var last) && now - last < ResendCooldown)
            return generic;
        LastCodeSent[key] = now;

        var code = await _users.GenerateUserTokenAsync(
            user, TokenOptions.DefaultEmailProvider, ResetPurpose);

        var html =
            "<div style=\"font-family:Arial,sans-serif;font-size:15px;color:#211922\">"
          + $"<p>Xin chào {WebUtility(user.FullName)},</p>"
          + "<p>Mã đặt lại mật khẩu BloodDispatch của bạn là:</p>"
          + $"<p style=\"font-size:28px;font-weight:bold;letter-spacing:6px\">{code}</p>"
          + "<p>Mã có hiệu lực trong vài phút. Nếu bạn không yêu cầu đặt lại mật khẩu, "
          + "hãy bỏ qua email này, mật khẩu của bạn vẫn giữ nguyên.</p>"
          + "</div>";

        try
        {
            await _mail.SendAsync(user.Email!, "Mã đặt lại mật khẩu BloodDispatch", html, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Khong bao loi ra ngoai: neu bao "gui that bai" thi nguoi la
            // biet duoc email nay co ton tai. Ghi log de nguoi phat trien sua.
            _logger.LogError(e, "Khong gui duoc email dat lai mat khau toi {UserId}", user.Id);
        }

        return generic;
    }

    /// <summary>Buoc 2: nhap ma + mat khau moi.</summary>
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordDto dto, CancellationToken ct)
    {
        const string invalid = "Mã xác nhận không đúng hoặc đã hết hạn.";

        var user = await _users.FindByEmailAsync((dto.Email ?? string.Empty).Trim());
        if (user is null)
            return BadRequest(new { message = invalid });

        if (await _users.IsLockedOutAsync(user))
            return BadRequest(new { message = "Nhập sai quá nhiều lần. Vui lòng thử lại sau 15 phút." });

        var code = (dto.Code ?? string.Empty).Trim();
        bool valid = code.Length == 6 && await _users.VerifyUserTokenAsync(
            user, TokenOptions.DefaultEmailProvider, ResetPurpose, code);

        if (!valid)
        {
            await _users.AccessFailedAsync(user);
            return BadRequest(new { message = invalid });
        }

        // Ma dung. Dung token dat lai noi bo cua Identity de doi mat khau:
        // ResetPasswordAsync kiem tra quy tac mat khau va doi security stamp,
        // nen ma 6 so vua dung cung het hieu luc luon.
        var resetToken = await _users.GeneratePasswordResetTokenAsync(user);
        var result = await _users.ResetPasswordAsync(user, resetToken, dto.NewPassword);

        if (!result.Succeeded)
            return BadRequest(new
            {
                message = "Mật khẩu mới không hợp lệ.",
                errors = result.Errors.Select(e => e.Description)
            });

        await _users.ResetAccessFailedCountAsync(user);

        // Dang xuat moi thiet bi dang dung mat khau cu
        await _tokens.RevokeRefreshTokenAsync(user);

        LastCodeSent.TryRemove(user.Id.ToString(), out _);

        return Ok(new { message = "Đã đặt lại mật khẩu. Vui lòng đăng nhập bằng mật khẩu mới." });
    }

    // -----------------------------------------------------------------
    private async Task<AuthResultDto> BuildAuthResultAsync(ApplicationUser user, Guid? donorId)
    {
        var roles = await _users.GetRolesAsync(user);
        var (accessToken, expiresAt) = _tokens.CreateAccessToken(user, roles);
        var refreshToken = await _tokens.IssueRefreshTokenAsync(user);

        string? hospitalName = user.HospitalId is { } hid
            ? await _db.Hospitals.Where(h => h.Id == hid).Select(h => h.Name).FirstOrDefaultAsync()
            : null;

        return new AuthResultDto
        {
            UserId = user.Id,
            DonorId = donorId,
            HospitalId = user.HospitalId,
            HospitalName = hospitalName,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            Roles = roles.ToList(),
            AccessToken = accessToken,
            AccessTokenExpiresAt = expiresAt,
            RefreshToken = refreshToken
        };
    }

    /// <summary>Ma hoa ky tu dac biet truoc khi chen ten nguoi dung vao HTML.</summary>
    private static string WebUtility(string? s)
        => System.Net.WebUtility.HtmlEncode(s ?? string.Empty);
}