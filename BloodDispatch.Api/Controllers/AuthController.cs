using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace BloodDispatch.Api.Controllers;

// =====================================================================
// DANG KY - DANG NHAP - XOAY TOKEN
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

    /// <summary>
    /// SRID 4326 la he toa do WGS84 - he ma GPS va Google Maps dung.
    /// Phai khop voi SRID cua du lieu seed, neu khong moi phep tinh
    /// khoang cach deu sai.
    /// </summary>
    private static readonly GeometryFactory Geo =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    public AuthController(
        AppDbContext db, UserManager<ApplicationUser> users, TokenService tokens)
    {
        _db = db;
        _users = users;
        _tokens = tokens;
    }

    // -----------------------------------------------------------------
    /// <summary>Dang ky tai khoan nguoi hien.</summary>
    [HttpPost("register")]
    public async Task<ActionResult<AuthResultDto>> Register(
        [FromBody] RegisterDto dto, CancellationToken ct)
    {
        if (await _users.FindByEmailAsync(dto.Email) is not null)
            return Conflict(new { message = "Email nay da duoc dang ky." });

        var today = DateOnly.FromDateTime(DateTime.Today);
        int age = today.Year - dto.DateOfBirth.Year;
        if (dto.DateOfBirth.AddYears(age) > today) age--;

        if (age is < 18 or > 60)
            return BadRequest(new { message = "Nguoi hien mau phai tu 18 den 60 tuoi." });

        if (dto.WeightKg < 45m)
            return BadRequest(new { message = "Can nang toi thieu la 45 kg." });

        if (dto.Latitude is < 8 or > 24 || dto.Longitude is < 102 or > 110)
            return BadRequest(new { message = "Toa do khong nam trong lanh tho Viet Nam." });

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = dto.Email,
            Email = dto.Email,
            PhoneNumber = dto.PhoneNumber,
            FullName = dto.FullName,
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
                message = "Khong tao duoc tai khoan.",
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
            AddressText = dto.AddressText,
            IsAvailable = true,
            HealthEligible = true,
            LastDonationDate = null,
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
        if (user is null || !await _users.CheckPasswordAsync(user, dto.Password))
            return Unauthorized(new { message = "Email hoac mat khau khong dung." });

        if (await _users.IsLockedOutAsync(user))
            return Unauthorized(new { message = "Tai khoan dang bi khoa tam thoi." });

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
            return Unauthorized(new { message = "Phien dang nhap khong hop le." });

        if (!await _tokens.ValidateRefreshTokenAsync(user, dto.RefreshToken))
            return Unauthorized(new { message = "Refresh token khong hop le hoac da het han." });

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

        return Ok(new { message = "Da dang xuat." });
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
}