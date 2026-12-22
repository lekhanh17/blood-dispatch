using NetTopologySuite.Geometries;
using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Domain.Entities;

public class Donor
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }
    public DateOnly DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public decimal WeightKg { get; set; }

    public Point Location { get; set; } = null!;
    public string AddressText { get; set; } = string.Empty;

    public bool IsAvailable { get; set; } = true;
    public bool HealthEligible { get; set; } = true;

    /// <summary>
    /// Tam hoan hien mau theo tu khai suc khoe (Thong tu 26/2013/TT-BYT,
    /// Dieu 5) den thoi diem nay. Null = khong bi hoan. Bo giai coi nguoi
    /// dang tam hoan la chua du dieu kien suc khoe (rang buoc C4).
    /// </summary>
    public DateTimeOffset? DeferredUntil { get; set; }

    public DateOnly? LastDonationDate { get; set; }

    /// <summary>
    /// Che pham da hien o lan gan nhat (muc 6.4). Thong tu 26/2013/TT-BYT
    /// Dieu 6: gian cach tinh theo loai da hien lan gan nhat - mau toan phan
    /// 12 tuan, gan tach tieu cau / huyet tuong 2 tuan. Null = khong ro, tinh
    /// nhu mau toan phan (an toan hon).
    /// </summary>
    public BloodComponent? LastDonationComponent { get; set; }

    /// <summary>
    /// Luc nguoi hien DONG Y cho benh vien goi dien / nhan SMS / Zalo truc
    /// tiep khi chua tra loi loi goi trong app. Null = chua dong y (mac dinh):
    /// so dien thoai chi lo ra khi ho da nhan loi, nhu truoc. Luu thoi diem
    /// chu khong luu bool de chung minh duoc da xin dong y tu luc nao (Luat
    /// Bao ve du lieu ca nhan 2025); rut lai thi tro ve null.
    /// </summary>
    public DateTimeOffset? DirectContactConsentAt { get; set; }

    /// <summary>
    /// Luc nhom mau duoc XAC MINH bang xet nghiem cua benh vien (ghi theo mot
    /// lan hien - Donation.TestedAt). Null = nhom mau con la TU KHAI luc dang
    /// ky: bo giai tinh ky vong nhan them he so GroupConfidence (mac dinh 0,9).
    /// </summary>
    public DateTimeOffset? BloodGroupVerifiedAt { get; set; }

    /// <summary>Benh vien da xet nghiem va xac minh nhom mau gan nhat.</summary>
    public Guid? BloodGroupVerifiedHospitalId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<Donation> Donations { get; set; } = new List<Donation>();
    public ICollection<Call> Calls { get; set; } = new List<Call>();
}

public class Hospital
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AddressText { get; set; } = string.Empty;
    public Point Location { get; set; } = null!;
    public string? Phone { get; set; }

    public ICollection<BloodRequest> BloodRequests { get; set; } = new List<BloodRequest>();
    public ICollection<BloodInventory> Inventories { get; set; } = new List<BloodInventory>();
}

public class Donation
{
    public Guid Id { get; set; }
    public Guid DonorId { get; set; }
    public Guid HospitalId { get; set; }
    public Guid? BloodRequestId { get; set; }

    public DateTimeOffset DonatedAt { get; set; }
    public int VolumeMl { get; set; }

    /// <summary>Che pham da hien (muc 6.4) - theo che pham cua yeu cau.</summary>
    public BloodComponent Component { get; set; } = BloodComponent.WholeBlood;

    // ---- Ket qua xet nghiem nhom mau cua don vi nay (tinh nang B) ----
    // Moi don vi mau deu duoc xet nghiem ABO/Rh truoc khi dua vao su dung.
    // Ghi MOT lan; null = chua ghi ket qua.

    public BloodGroup? TestedBloodGroup { get; set; }
    public RhFactor? TestedRhFactor { get; set; }

    /// <summary>Nhom mau nguoi hien dang khai luc ghi ket qua (de doi chieu ve sau).</summary>
    public BloodGroup? DeclaredBloodGroup { get; set; }
    public RhFactor? DeclaredRhFactor { get; set; }

    public DateTimeOffset? TestedAt { get; set; }
    public Guid? TestedByUserId { get; set; }

    /// <summary>
    /// true = nhom mau xet nghiem KHONG dung duoc cho benh nhan cua yeu cau,
    /// don vi nay da bi tru khoi so don vi da du (UnitsFulfilled).
    /// </summary>
    public bool ExcludedFromRequest { get; set; }

    public Donor Donor { get; set; } = null!;
    public Hospital Hospital { get; set; } = null!;
    public BloodRequest? BloodRequest { get; set; }
}

public class BloodRequest
{
    public Guid Id { get; set; }
    public Guid HospitalId { get; set; }

    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }

    /// <summary>Che pham can (muc 6.4). Mac dinh mau toan phan nhu truoc.</summary>
    public BloodComponent Component { get; set; } = BloodComponent.WholeBlood;

    public int UnitsNeeded { get; set; }
    public int UnitsFulfilled { get; set; }

    public DateTimeOffset Deadline { get; set; }
    public RequestPriority Priority { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Open;
    public int EscalationLevel { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }

    public Hospital Hospital { get; set; } = null!;
    public ICollection<CallRound> CallRounds { get; set; } = new List<CallRound>();
}

public class CallRound
{
    public Guid Id { get; set; }
    public Guid BloodRequestId { get; set; }

    public int RoundNumber { get; set; }
    public int EscalationLevel { get; set; }
    public int CandidateCount { get; set; }
    public int SolverDurationMs { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public BloodRequest BloodRequest { get; set; } = null!;
    public ICollection<Call> Calls { get; set; } = new List<Call>();
    public DecisionLog? DecisionLog { get; set; }
}

public class Call
{
    public Guid Id { get; set; }
    public Guid CallRoundId { get; set; }
    public Guid DonorId { get; set; }

    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public NotificationChannel Channel { get; set; }

    public decimal Score { get; set; }
    public decimal PredictedProbability { get; set; }
    public int TravelTimeMinutes { get; set; }
    public double DistanceMeters { get; set; }
    public int WeeksSinceLastDonation { get; set; }
    public int RecentCallCount { get; set; }

    public CallResponseStatus ResponseStatus { get; set; } = CallResponseStatus.Pending;
    public DateTimeOffset? RespondedAt { get; set; }

    /// <summary>
    /// Luc nguoi hien tu huy sau khi da nhan loi. RespondedAt van giu luc
    /// nhan loi, de tinh duoc nguoi do da "giu cho" bao lau truoc khi huy.
    /// </summary>
    public DateTimeOffset? CancelledAt { get; set; }

    /// <summary>
    /// Ma ly do huy (xem CallCancelReasons). Luu MA chu khong luu chu tu do:
    /// khong de nguoi hien go thong tin suc khoe chi tiet vao day, va dieu
    /// phoi vien thong ke duoc theo tung ly do.
    /// </summary>
    public string? CancelReason { get; set; }

    /// <summary>
    /// Gio den du kien do CHINH nguoi hien bao (bam "Con khoang 15/30/45
    /// phut"). Null = chua bao: man hinh dieu phoi tu tinh tu RespondedAt +
    /// TravelTimeMinutes va ghi ro la uoc tinh.
    /// </summary>
    public DateTimeOffset? EtaAt { get; set; }

    /// <summary>
    /// Lan gan nhat dieu phoi vien lien he truc tiep (goi / SMS / Zalo) voi
    /// nguoi nay cho loi goi nay. Hien tren man chi tiet de dieu phoi vien
    /// khac khong goi chong len; dong thoi la nhat ky moi lan lo so dien thoai.
    /// </summary>
    public DateTimeOffset? LastContactAt { get; set; }
    public ContactChannel? LastContactChannel { get; set; }

    /// <summary>Tai khoan dieu phoi vien da lien he (khong dat khoa ngoai: chi de tra cuu ten).</summary>
    public Guid? LastContactByUserId { get; set; }

    public CallRound CallRound { get; set; } = null!;
    public Donor Donor { get; set; } = null!;

    /// <summary>Phieu khai truoc (muc 6.9). Null = nguoi hien chua khai.</summary>
    public PreScreening? PreScreening { get; set; }
}

/// <summary>
/// PHIEU KHAI TRUOC tren duong den benh vien (muc 6.9).
///
/// Tach bang rieng thay vi them cot vao Calls vi day la du lieu suc khoe:
///   - cac truy van Calls (rat nhieu) khong vo tinh keo theo cau tra loi;
///   - xoa duoc ca phieu sau khi loi goi ket thuc ma khong dung toi Calls
///     (CallHousekeeping xoa sau 24 gio) - giu du lieu suc khoe it nhat co the.
///
/// Phieu nay KHONG thay the phieu chinh thuc theo Phu luc 2 Thong tu
/// 26/2013/TT-BYT: nguoi hien van ky phieu giay tai benh vien. Muc dich chi
/// la de nhan vien doc truoc, rut ngan thoi gian hoi lai tung cau.
/// </summary>
public class PreScreening
{
    /// <summary>Khoa chinh dong thoi la khoa ngoai: moi loi goi toi da mot phieu.</summary>
    public Guid CallId { get; set; }

    /// <summary>Phien ban bo cau hoi (PreScreeningForm.Version) luc khai.</summary>
    public string FormVersion { get; set; } = string.Empty;

    /// <summary>Cau tra loi dang JSON (ma cau hoi -> ma tra loi), khong chua chu tu do.</summary>
    public string AnswersJson { get; set; } = "{}";

    /// <summary>Co cau tra loi cho thay co the khong dat kham.</summary>
    public bool Flagged { get; set; }

    /// <summary>Luc nguoi hien tich o cam doan (bat buoc, khong tich san).</summary>
    public DateTimeOffset ConsentedAt { get; set; }

    /// <summary>Luc gui lan gan nhat (nguoi hien duoc sua lai phieu).</summary>
    public DateTimeOffset SubmittedAt { get; set; }

    public Call Call { get; set; } = null!;
}

public class Device
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FcmToken { get; set; } = string.Empty;
    public string Platform { get; set; } = "android";
    public DateTimeOffset LastSeenAt { get; set; }
}

/// <summary>
/// Mot LO trong kho (muc 6.4): so don vi cung nhom mau, cung che pham, cung
/// han dung. Cac tui cung han dung duoc gop chung mot dong.
///
/// ExpiryDate null = so lieu cu nhap truoc khi co han dung (khong ro han).
/// Van tinh la con dung, nhung lay SAU cac lo co han (FEFO).
/// </summary>
public class BloodInventory
{
    public Guid Id { get; set; }
    public Guid HospitalId { get; set; }
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }
    public BloodComponent Component { get; set; } = BloodComponent.WholeBlood;

    /// <summary>Dung duoc het ngay nay; tu ngay hom sau la qua han.</summary>
    public DateOnly? ExpiryDate { get; set; }

    public int UnitsAvailable { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Hospital Hospital { get; set; } = null!;
}

/// <summary>
/// So cai kho (muc 6.4): MOI thay doi ton kho ghi mot dong. Khong sua, khong
/// xoa. Dung de truy vet va de tinh muc tieu thu trung binh (muc 6.8).
/// </summary>
public class InventoryMovement
{
    public Guid Id { get; set; }
    public Guid HospitalId { get; set; }
    public BloodGroup BloodGroup { get; set; }
    public RhFactor RhFactor { get; set; }
    public BloodComponent Component { get; set; }
    public DateOnly? ExpiryDate { get; set; }

    /// <summary>Duong = nhap them, am = lay ra.</summary>
    public int Delta { get; set; }

    public InventoryMovementReason Reason { get; set; }

    /// <summary>Yeu cau mau lien quan (khi xuat cho yeu cau).</summary>
    public Guid? BloodRequestId { get; set; }

    /// <summary>Nguoi thao tac; null = he thong tu lam (dieu phoi, quet han).</summary>
    public Guid? UserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public class DecisionLog
{
    public Guid Id { get; set; }
    public Guid CallRoundId { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }

    public CallRound CallRound { get; set; } = null!;
}
/// <summary>
/// Tinh nang C - nguoi hien CHU DONG dang ky hien tai mot benh vien (thuong
/// la benh vien dang thieu nhom mau cua ho). Benh vien xac nhan gio hen,
/// tu choi, roi danh dau da hien / khong den.
/// </summary>
public class DonationOffer
{
    public Guid Id { get; set; }
    public Guid DonorId { get; set; }
    public Guid HospitalId { get; set; }

    /// <summary>Ngay va khung gio nguoi hien chon.</summary>
    public DateOnly PreferredDate { get; set; }
    public OfferSlot Slot { get; set; }

    /// <summary>
    /// Khung gio tinh ra luc tao (gio dia phuong cua may chu). Luu san de
    /// tac vu don dep loc thang bang SQL: qua WindowEnd ma van Pending -> Expired.
    /// </summary>
    public DateTimeOffset WindowStart { get; set; }
    public DateTimeOffset WindowEnd { get; set; }

    public OfferStatus Status { get; set; } = OfferStatus.Pending;
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gio hen benh vien chot (Accepted).</summary>
    public DateTimeOffset? ScheduledAt { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }
    public Guid? RespondedByUserId { get; set; }

    /// <summary>Ma ly do tu choi (OfferRules.DeclineReasons).</summary>
    public string? DeclineReason { get; set; }

    /// <summary>Luc ket thuc (Declined / Cancelled / Completed / NoShow / Expired).</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>Lan hien duoc tao khi Completed.</summary>
    public Guid? DonationId { get; set; }

    /// <summary>Yeu cau mau ma don vi nay duoc tinh vao (neu co).</summary>
    public Guid? BloodRequestId { get; set; }

    public Donor Donor { get; set; } = null!;
    public Hospital Hospital { get; set; } = null!;
}
