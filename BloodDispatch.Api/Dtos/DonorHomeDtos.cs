namespace BloodDispatch.Api.Dtos;

// =====================================================================
// DTO cua the "Trang chu" phia nguoi hien.
// Gom bon phan vao MOT loi goi de man hinh mo len la co du:
//   1. The hien mau (ma QR)
//   2. Benh vien gan day dang thieu nhom mau minh cho duoc
//   3. Thanh tich hien mau
//   4. Bang tuong thich nhom mau cua minh
// =====================================================================

public sealed class DonorHomeDto
{
    public Guid DonorId { get; set; }

    /// <summary>
    /// Noi dung ma QR tren the. Dieu phoi vien quet ma nay tai benh vien
    /// de xac nhan "Da hien" dung nguoi, khong phai tim ten trong danh sach.
    /// </summary>
    public string QrPayload { get; set; } = string.Empty;

    /// <summary>Tinh nang D: ma QR het han luc nay (lay ma moi qua /api/donors/me/qr).</summary>
    public DateTimeOffset QrExpiresAt { get; set; }

    /// <summary>So giay con hieu luc, xem DonorQrDto.ExpiresInSeconds.</summary>
    public int QrExpiresInSeconds { get; set; }

    public DonorAchievementDto Achievements { get; set; } = new();
    public BloodCompatibilityDto Compatibility { get; set; } = new();
    public List<HospitalShortageDto> Shortages { get; set; } = new();

    /// <summary>
    /// Tam hoan hien mau theo tu khai suc khoe den thoi diem nay.
    /// Null hoac da qua = khong bi hoan.
    /// </summary>
    public DateTimeOffset? DeferredUntil { get; set; }

    /// <summary>Ban kinh tim benh vien thieu mau, de man hinh ghi ro.</summary>
    public double ShortageRadiusKm { get; set; }
}

public sealed class DonorAchievementDto
{
    public int TotalDonations { get; set; }
    public int TotalVolumeMl { get; set; }

    /// <summary>So ca cap cuu (yeu cau mau) khac nhau da hien cho.</summary>
    public int RequestsHelped { get; set; }

    public DateTimeOffset? FirstDonationAt { get; set; }
    public DateTimeOffset? LastDonationAt { get; set; }
    public string? LastHospitalName { get; set; }
}

public sealed class BloodCompatibilityDto
{
    public string BloodGroupText { get; set; } = string.Empty;

    /// <summary>Benh nhan nhom nao nhan duoc mau cua minh.</summary>
    public List<string> CanDonateTo { get; set; } = new();

    /// <summary>Minh nhan duoc mau cua nhom nao.</summary>
    public List<string> CanReceiveFrom { get; set; } = new();
}

public sealed class HospitalShortageDto
{
    public Guid HospitalId { get; set; }
    public string HospitalName { get; set; } = string.Empty;
    public double DistanceKm { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    /// <summary>Nhom mau dang thieu (minh cho duoc), vd. "A+".</summary>
    public string BloodGroupText { get; set; } = string.Empty;

    /// <summary>Ton kho hien tai. Null = benh vien chua nhap so lieu nhom nay.</summary>
    public int? UnitsAvailable { get; set; }

    /// <summary>So yeu cau dang mo cua nhom nay tai benh vien.</summary>
    public int OpenRequests { get; set; }

    /// <summary>Co yeu cau Khan cap / Nguy kich dang mo.</summary>
    public bool Urgent { get; set; }
}