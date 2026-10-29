using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BloodDispatch.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace BloodDispatch.Api.Services;

// =====================================================================
// SINH VA KIEM TRA TOKEN
//
// Mo hinh hai token:
//   Access token  - song 15 phut, mang theo danh tinh va vai tro.
//                   Ngan han nen lo ra cung it thiet hai.
//   Refresh token - song 30 ngay, chi dung de xin access token moi.
//                   XOAY VONG: moi lan dung xong la bi thay bang token moi.
//
// Vi sao khong dung mot token song lau? Vi access token khong thu hoi duoc
// - he thong chi kiem chu ky chu khong tra co so du lieu. Neu no song 30 ngay
// thi nguoi dung bi lo token se bi mao danh suot 30 ngay. Rut xuong 15 phut
// la gioi han thiet hai, con refresh token thi THU HOI DUOC vi no co luu lai.
//
// Refresh token luu trong bang AspNetUserTokens co san cua Identity,
// nen khong can tao bang moi va khong can chay migration.
// =====================================================================

public sealed class TokenService
{
    private const string Provider = "BloodDispatch";
    private const string TokenName = "RefreshToken";

    private readonly IConfiguration _cfg;
    private readonly UserManager<ApplicationUser> _users;

    public TokenService(IConfiguration cfg, UserManager<ApplicationUser> users)
    {
        _cfg = cfg;
        _users = users;
    }

    // -----------------------------------------------------------------
    public (string Token, DateTimeOffset ExpiresAt) CreateAccessToken(
        ApplicationUser user, IEnumerable<string> roles)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(GetSigningKey()));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        int minutes = int.TryParse(_cfg["Jwt:AccessTokenMinutes"], out var m) ? m : 15;
        var expires = DateTimeOffset.Now.AddMinutes(minutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new("fullName", user.FullName),
            // Jti la ma duy nhat cua tung token, dung de truy vet va thu hoi
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

        // Pham vi benh vien cua dieu phoi vien. Nhung thang vao token de moi
        // lan goi API khong phai tra lai co so du lieu.
        //
        // Danh doi: doi benh vien cua mot nguoi thi token cu van mang benh vien
        // cu cho den khi het han, toi da 15 phut. Chap nhan duoc, va cung la
        // ly do access token phai ngan han.
        if (user.HospitalId is { } hospitalId)
            claims.Add(new Claim("hospitalId", hospitalId.ToString()));

        var token = new JwtSecurityToken(
            issuer: _cfg["Jwt:Issuer"],
            audience: _cfg["Jwt:Audience"],
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    // -----------------------------------------------------------------
    /// <summary>
    /// Cap refresh token moi va huy token cu. Goi ca luc dang nhap
    /// lan luc xoay vong.
    /// </summary>
    public async Task<string> IssueRefreshTokenAsync(ApplicationUser user)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        int days = int.TryParse(_cfg["Jwt:RefreshTokenDays"], out var d) ? d : 30;
        var expiresAt = DateTimeOffset.Now.AddDays(days);

        // Luu dang "chuoi_token|thoi_diem_het_han"
        var stored = $"{raw}|{expiresAt.ToUnixTimeSeconds()}";

        await _users.RemoveAuthenticationTokenAsync(user, Provider, TokenName);
        await _users.SetAuthenticationTokenAsync(user, Provider, TokenName, stored);

        return raw;
    }

    // -----------------------------------------------------------------
    public async Task<bool> ValidateRefreshTokenAsync(ApplicationUser user, string presented)
    {
        if (string.IsNullOrWhiteSpace(presented)) return false;

        var stored = await _users.GetAuthenticationTokenAsync(user, Provider, TokenName);
        if (stored is null) return false;

        var parts = stored.Split('|');
        if (parts.Length != 2) return false;

        if (!long.TryParse(parts[1], out var unix)) return false;
        if (DateTimeOffset.FromUnixTimeSeconds(unix) < DateTimeOffset.Now) return false;

        // So sanh theo thoi gian co dinh de khong lo thong tin qua do tre.
        // So sanh bang dau == se tra ve som o ky tu dau tien khac nhau,
        // ke tan cong do duoc tung ky tu mot.
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(parts[0]),
            Encoding.UTF8.GetBytes(presented));
    }

    // -----------------------------------------------------------------
    public Task RevokeRefreshTokenAsync(ApplicationUser user)
        => _users.RemoveAuthenticationTokenAsync(user, Provider, TokenName);

    // -----------------------------------------------------------------
    private string GetSigningKey()
    {
        var key = _cfg["Jwt:Key"];

        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
            throw new InvalidOperationException(
                "Thieu Jwt:Key trong appsettings.json, hoac khoa ngan hon 32 ky tu. "
              + "Thuat toan HMAC-SHA256 yeu cau khoa toi thieu 256 bit.");

        return key;
    }
}