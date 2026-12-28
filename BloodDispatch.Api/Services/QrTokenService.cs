using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace BloodDispatch.Api.Services;

// =====================================================================
// TINH NANG D - MA QR KY SO, CO HAN
//
// Truoc: QR la "BLOODDISPATCH:DONOR:<donorId>" co dinh - chup man hinh la
// dung mai, va lo ma nguoi hien. Gio: QR mang ma nguoi hien + gio het
// han, ky HMAC-SHA256 bang khoa cua may chu.
//
//   "BD1." + base64url( donorId(16 byte) | het han unix giay(8 byte) | chu ky(16 byte) )
//
// - Khong ai sua duoc ma nguoi hien hay gio het han ma khong co khoa.
// - Het han sau Qr:TtlMinutes (mac dinh 10 phut): anh chup man hinh cu
//   khong dung duoc; app tu lay ma moi truoc khi het han.
// - Chu ky cat con 128 bit: du chong gia mao (2^128 lan doan), ma QR
//   ngan (58 ky tu ca tien to) nen quet nhanh ca khi man hinh do sang thap.
// - Khoa: Qr:SigningKey neu co cau hinh (>= 32 ky tu); khong thi suy ra
//   tu Jwt:Key bang HMAC voi nhan rieng - doi khoa JWT la ma QR cu het
//   hieu luc theo, khong them bi mat nao phai quan ly.
// =====================================================================

public enum QrError { None, Malformed, BadSignature, Expired, Legacy }

public readonly record struct QrVerifyResult(QrError Error, Guid DonorId, DateTimeOffset ExpiresAt)
{
    public bool Ok => Error == QrError.None;

    /// <summary>Loi cho dieu phoi vien (khong dau, giong cac loi API khac).</summary>
    public string Message => Error switch
    {
        QrError.Expired => "Mã QR đã hết hạn. Người hiến mở lại Thẻ người hiến để lấy mã mới.",
        QrError.Legacy => "Mã QR cũ (không có chữ ký). Người hiến cập nhật ứng dụng rồi mở lại Thẻ người hiến.",
        QrError.BadSignature => "Mã QR không hợp lệ (sai chữ ký).",
        _ => "Không đọc được mã QR này."
    };
}

public sealed class QrTokenService
{
    public const string Prefix = "BD1.";
    public const string LegacyPrefix = "BLOODDISPATCH:DONOR:";

    private const int SignatureBytes = 16;
    private const int PayloadBytes = 16 + 8;

    /// <summary>Lech dong ho chap nhan duoc giua may nguoi hien va may chu.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    private readonly byte[] _key;

    public TimeSpan Ttl { get; }

    public QrTokenService(IConfiguration cfg)
        : this(ResolveKey(cfg), TimeSpan.FromMinutes(Math.Clamp(cfg.GetValue("Qr:TtlMinutes", 10), 1, 60)))
    {
    }

    public QrTokenService(byte[] key, TimeSpan ttl)
    {
        if (key.Length < 32) throw new ArgumentException("Khoa ky QR phai dai it nhat 32 byte.");
        _key = key;
        Ttl = ttl;
    }

    private static byte[] ResolveKey(IConfiguration cfg)
    {
        var own = cfg["Qr:SigningKey"];
        if (!string.IsNullOrWhiteSpace(own))
        {
            if (own.Length < 32)
                throw new InvalidOperationException("Qr:SigningKey phai dai it nhat 32 ky tu.");
            return Encoding.UTF8.GetBytes(own);
        }

        var jwt = cfg["Jwt:Key"]
                  ?? throw new InvalidOperationException("Thieu Jwt:Key de suy ra khoa ky ma QR.");
        return DeriveKey(jwt);
    }

    /// <summary>Khoa rieng cho QR suy tu khoa JWT (khac khoa JWT, cung doi theo no).</summary>
    public static byte[] DeriveKey(string jwtKey) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwtKey), Encoding.UTF8.GetBytes("blooddispatch-qr-v1"));

    public (string Token, DateTimeOffset ExpiresAt) Issue(Guid donorId, DateTimeOffset now)
    {
        // Lam tron xuong giay: gio het han ghi trong ma tinh theo giay.
        var expires = DateTimeOffset.FromUnixTimeSeconds((now + Ttl).ToUnixTimeSeconds());

        Span<byte> buf = stackalloc byte[PayloadBytes + SignatureBytes];
        donorId.TryWriteBytes(buf[..16]);
        BinaryPrimitives.WriteInt64BigEndian(buf.Slice(16, 8), expires.ToUnixTimeSeconds());
        Sign(buf[..PayloadBytes]).AsSpan(0, SignatureBytes).CopyTo(buf[PayloadBytes..]);

        return (Prefix + Base64Url(buf), expires.ToOffset(now.Offset));
    }

    public QrVerifyResult Verify(string? raw, DateTimeOffset now)
    {
        var s = raw?.Trim() ?? string.Empty;

        if (s.StartsWith(LegacyPrefix, StringComparison.Ordinal))
            return new(QrError.Legacy, Guid.Empty, default);
        if (!s.StartsWith(Prefix, StringComparison.Ordinal))
            return new(QrError.Malformed, Guid.Empty, default);

        byte[] bytes;
        try
        {
            bytes = FromBase64Url(s[Prefix.Length..]);
        }
        catch (FormatException)
        {
            return new(QrError.Malformed, Guid.Empty, default);
        }

        if (bytes.Length != PayloadBytes + SignatureBytes)
            return new(QrError.Malformed, Guid.Empty, default);

        var expected = Sign(bytes.AsSpan(0, PayloadBytes)).AsSpan(0, SignatureBytes);
        // So sanh thoi gian khong doi: khong de lo chu ky dung bao nhieu byte.
        if (!CryptographicOperations.FixedTimeEquals(expected, bytes.AsSpan(PayloadBytes)))
            return new(QrError.BadSignature, Guid.Empty, default);

        var donorId = new Guid(bytes.AsSpan(0, 16));
        var expires = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(16, 8)));

        if (now > expires + ClockSkew)
            return new(QrError.Expired, donorId, expires);

        return new(QrError.None, donorId, expires);
    }

    private byte[] Sign(ReadOnlySpan<byte> payload) => HMACSHA256.HashData(_key, payload);

    private static string Base64Url(ReadOnlySpan<byte> data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var b64 = s.Replace('-', '+').Replace('_', '/');
        switch (b64.Length % 4)
        {
            case 2: b64 += "=="; break;
            case 3: b64 += "="; break;
            case 1: throw new FormatException();
        }
        return Convert.FromBase64String(b64);
    }
}
