using BloodDispatch.Api.Dtos;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// TINH NANG C - NGUOI HIEN CHU DONG DANG KY HIEN ("request nguoc")
//
// Nguoi hien thay benh vien gan minh dang thieu nhom mau minh cho duoc ->
// dang ky mot ngay + khung gio. Benh vien nhan (chot gio hen) hoac tu
// choi; den gio thi danh dau Da hien (tao Donation, co the tinh vao mot
// yeu cau dang mo) hoac Khong den.
//
// Dieu kien hien kiem tra o MAY CHU, giong rang buoc cung cua bo giai
// (TT 26/2013 + muc 6.4): suc khoe, tuoi, can nang, gian cach theo che
// pham da hien, tam hoan. Kiem lai luc benh vien Nhan va luc Da hien vi
// giua chung nguoi hien co the vua hien o noi khac.
//
// Khong co o ghi chu tu do (giong ly do huy loi goi): tranh thong tin suc
// khoe lot vao co so du lieu (Luat Bao ve du lieu ca nhan 91/2025).
// =====================================================================

public static class OfferRules
{
    /// <summary>Dang ky toi da bao nhieu ngay toi (tinh ca hom nay).</summary>
    public const int MaxDaysAhead = 7;

    /// <summary>
    /// Lich da hen qua khung gio bao lau thi thoi chan nguoi hien dang ky
    /// moi (benh vien quen danh dau Da hien / Khong den).
    /// </summary>
    public static readonly TimeSpan AcceptedGrace = TimeSpan.FromHours(12);

    public sealed record SlotInfo(OfferSlot Slot, string Label, TimeOnly Start, TimeOnly End)
    {
        public string Text => $"{Label} {Start:HH\\:mm}–{End:HH\\:mm}";
    }

    /// <summary>Gio tiep nhan hien mau pho bien cua benh vien (sang / chieu).</summary>
    public static readonly IReadOnlyList<SlotInfo> Slots = new[]
    {
        new SlotInfo(OfferSlot.Morning, "Sáng", new TimeOnly(7, 30), new TimeOnly(11, 30)),
        new SlotInfo(OfferSlot.Afternoon, "Chiều", new TimeOnly(13, 30), new TimeOnly(16, 30))
    };

    public static SlotInfo SlotOf(OfferSlot s) => Slots.First(x => x.Slot == s);

    /// <summary>Khung gio theo gio dia phuong cua may chu.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End) Window(DateOnly date, OfferSlot slot)
    {
        var info = SlotOf(slot);
        return (Local(date, info.Start), Local(date, info.End));
    }

    private static DateTimeOffset Local(DateOnly d, TimeOnly t)
    {
        var dt = d.ToDateTime(t);
        return new DateTimeOffset(dt, TimeZoneInfo.Local.GetUtcOffset(dt));
    }

    public sealed record Reason(string Code, string Text);

    public static readonly IReadOnlyList<Reason> DeclineReasons = new[]
    {
        new Reason("EnoughStock", "Bệnh viện đã đủ máu nhóm này"),
        new Reason("NoCapacity", "Không còn chỗ tiếp nhận khung giờ này"),
        new Reason("NotEligible", "Chưa đủ điều kiện hiến máu lần này"),
        new Reason("Other", "Lý do khác")
    };

    public static bool IsValidReason(string? code) =>
        !string.IsNullOrWhiteSpace(code)
        && DeclineReasons.Any(r => string.Equals(r.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string NormalizeReason(string code) =>
        DeclineReasons.First(r => string.Equals(r.Code, code.Trim(), StringComparison.OrdinalIgnoreCase)).Code;

    /// <summary>
    /// He thong tu dong: nguoi hien vua hien o lan khac nen chua du gian cach
    /// cho lich nay. Khong nam trong DeclineReasons - benh vien khong chon duoc.
    /// </summary>
    public const string AlreadyDonated = "AlreadyDonated";

    public static string? DescribeReason(string? code) =>
        code is null ? null
        : code == AlreadyDonated ? "Bạn vừa hiến máu ở lần khác"
        : DeclineReasons.FirstOrDefault(r => r.Code == code)?.Text ?? code;

    /// <summary>
    /// Dang ky con "song" (chan dang ky moi, va Accepted thi chan bo giai goi
    /// nguoi nay o ca khac). Pending qua khung gio coi nhu het han ngay, khong
    /// cho tac vu don dep.
    /// </summary>
    public static bool IsActive(OfferStatus status, DateTimeOffset windowEnd, DateTimeOffset now) =>
        status switch
        {
            OfferStatus.Pending => windowEnd > now,
            OfferStatus.Accepted => windowEnd + AcceptedGrace > now,
            _ => false
        };

    /// <summary>Trang thai hien thi: Pending da qua khung gio hien la Expired.</summary>
    public static OfferStatus Effective(OfferStatus status, DateTimeOffset windowEnd, DateTimeOffset now) =>
        status == OfferStatus.Pending && windowEnd <= now ? OfferStatus.Expired : status;
}

public sealed class OfferService
{
    private static readonly SolverOptions Rules = new();

    private readonly AppDbContext _db;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OfferService> _logger;

    public OfferService(AppDbContext db, IServiceScopeFactory scopeFactory, ILogger<OfferService> logger)
    {
        _db = db;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>Viec gui thong bao nen dang chay. Kiem thu cho de doc "da gui gi".</summary>
    public Task BackgroundWork { get; private set; } = Task.CompletedTask;

    // =================================================================
    // DIEU KIEN HIEN
    // =================================================================

    /// <summary>
    /// Ly do nguoi hien KHONG hien duoc vao ngay [date]; null = duoc. Chi xet
    /// ho so (suc khoe, tuoi, can nang, gian cach, tam hoan) - khong xet
    /// lich ban.
    /// </summary>
    public static string? ProfileProblem(Donor d, DateOnly date, DateTimeOffset windowStart)
    {
        if (!d.HealthEligible)
            return "Ho so suc khoe dang ghi chua du dieu kien hien mau.";

        if (d.DeferredUntil is { } until && until > windowStart)
            return $"Ban dang tam hoan hien mau den {until.ToLocalTime():dd/MM/yyyy}.";

        if (NextEligibleDate(d) is { } next && next > date)
            return $"Ban co the hien lai tu ngay {next:dd/MM/yyyy}.";

        int age = date.Year - d.DateOfBirth.Year;
        if (d.DateOfBirth.AddYears(age) > date) age--;
        if (age < Rules.MinAge || age > Rules.MaxAge)
            return $"Do tuoi hien mau la tu {Rules.MinAge} den {Rules.MaxAge}.";

        if (d.WeightKg < Rules.MinWeightFor(d.Gender))
            return $"Can nang toi thieu de hien mau la {Rules.MinWeightFor(d.Gender):0} kg.";

        return null;
    }

    /// <summary>Ngay som nhat duoc hien lai theo gian cach (muc 6.4). Null = chua hien.</summary>
    public static DateOnly? NextEligibleDate(Donor d) =>
        d.LastDonationDate is { } last
            ? last.AddDays(BloodComponents.MinGapDays(d.LastDonationComponent, Rules))
            : null;

    /// <summary>Ly do dang ban (dang toi ca cap cuu, hoac da co dang ky khac); null = ranh.</summary>
    private async Task<string?> BusyProblemAsync(Guid donorId, Guid? exceptOfferId, DateTimeOffset now, CancellationToken ct)
    {
        bool onTheWay = await _db.Calls.AnyAsync(
            c => c.DonorId == donorId && c.ResponseStatus == CallResponseStatus.Accepted
                 && c.CallRound.BloodRequest.Status == RequestStatus.Open, ct);
        if (onTheWay)
            return "Ban dang tren duong toi mot ca cap cuu - hoan thanh xong roi dang ky sau.";

        var others = await _db.DonationOffers
            .Where(o => o.DonorId == donorId && o.Id != exceptOfferId
                     && (o.Status == OfferStatus.Pending || o.Status == OfferStatus.Accepted))
            .Select(o => new { o.Status, o.WindowEnd })
            .ToListAsync(ct);
        if (others.Any(o => OfferRules.IsActive(o.Status, o.WindowEnd, now)))
            return "Ban da co mot dang ky hien mau dang cho xu ly.";

        return null;
    }

    private async Task<Donor> DonorOfUserAsync(Guid userId, CancellationToken ct) =>
        await _db.Donors.FirstOrDefaultAsync(d => d.UserId == userId, ct)
        ?? throw new KeyNotFoundException("Tai khoan nay chua co ho so nguoi hien.");

    public async Task<OfferEligibilityDto> EligibilityAsync(Guid userId, CancellationToken ct = default)
    {
        var donor = await DonorOfUserAsync(userId, ct);
        var now = DateTimeOffset.Now;
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var latest = today.AddDays(OfferRules.MaxDaysAhead - 1);

        // Ngay som nhat trong cua so 7 ngay ma ho so cho phep hien.
        DateOnly? earliest = null;
        for (var d = today; d <= latest && earliest is null; d = d.AddDays(1))
        {
            bool anySlot = OfferRules.Slots.Any(s =>
            {
                var (start, end) = OfferRules.Window(d, s.Slot);
                return end > now && ProfileProblem(donor, d, start) is null;
            });
            if (anySlot) earliest = d;
        }

        string? reason = await BusyProblemAsync(donor.Id, null, now, ct);
        if (reason is null && earliest is null)
        {
            // Ly do cu the theo ngay cuoi cua so (thuong la gian cach / tam hoan).
            var (start, _) = OfferRules.Window(latest, OfferSlot.Morning);
            reason = ProfileProblem(donor, latest, start)
                     ?? $"Khong con khung gio nao trong {OfferRules.MaxDaysAhead} ngay toi.";
        }

        return new OfferEligibilityDto
        {
            CanOffer = reason is null,
            Reason = reason,
            EarliestDate = earliest,
            LatestDate = latest,
            NextEligibleDate = NextEligibleDate(donor),
            Slots = OfferRules.Slots.Select(s => new OfferSlotDto
            {
                Slot = s.Slot,
                Label = s.Label,
                Start = s.Start.ToString("HH:mm"),
                End = s.End.ToString("HH:mm")
            }).ToList()
        };
    }

    // =================================================================
    // PHIA NGUOI HIEN
    // =================================================================

    public async Task<MyOfferDto> CreateAsync(Guid userId, CreateOfferDto dto, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(dto.Slot))
            throw new ArgumentException("Khung gio khong hop le.");

        var donor = await DonorOfUserAsync(userId, ct);
        var now = DateTimeOffset.Now;
        var today = DateOnly.FromDateTime(now.LocalDateTime);

        if (dto.PreferredDate < today || dto.PreferredDate > today.AddDays(OfferRules.MaxDaysAhead - 1))
            throw new ArgumentException($"Chi dang ky duoc trong {OfferRules.MaxDaysAhead} ngay toi.");

        var (start, end) = OfferRules.Window(dto.PreferredDate, dto.Slot);
        if (end <= now)
            throw new ArgumentException("Khung gio nay da qua.");

        var hospital = await _db.Hospitals.FirstOrDefaultAsync(h => h.Id == dto.HospitalId, ct)
                       ?? throw new KeyNotFoundException("Khong tim thay benh vien.");

        var problem = ProfileProblem(donor, dto.PreferredDate, start)
                      ?? await BusyProblemAsync(donor.Id, null, now, ct);
        if (problem is not null) throw new InvalidOperationException(problem);

        // Dang ky cu da qua han nhung tac vu don dep chua chay toi: dong lai
        // TRUOC khi them moi, neu khong chi muc "mot dang ky dang mo moi
        // nguoi" cua SQL Server se chan nham.
        var stale = await _db.DonationOffers
            .Where(o => o.DonorId == donor.Id
                     && (o.Status == OfferStatus.Pending || o.Status == OfferStatus.Accepted))
            .ToListAsync(ct);
        foreach (var o in stale.Where(o => !OfferRules.IsActive(o.Status, o.WindowEnd, now)))
        {
            o.Status = OfferStatus.Expired;
            o.ClosedAt = now;
        }
        if (_db.ChangeTracker.HasChanges()) await SaveOfferAsync(ct);

        var offer = new DonationOffer
        {
            Id = Guid.NewGuid(),
            DonorId = donor.Id,
            HospitalId = hospital.Id,
            PreferredDate = dto.PreferredDate,
            Slot = dto.Slot,
            WindowStart = start,
            WindowEnd = end,
            Status = OfferStatus.Pending,
            CreatedAt = now
        };
        _db.DonationOffers.Add(offer);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (DbWriteConflicts.IsWriteConflict(e))
        {
            // Chi muc duy nhat co loc (mot dang ky Pending / Accepted moi nguoi):
            // hai lan bam gui cung luc.
            throw new InvalidOperationException("Ban da co mot dang ky hien mau dang cho xu ly.");
        }

        string group = BloodTestService.Format(donor.BloodGroup, donor.RhFactor);
        QueueHospital(hospital.Id, "Người hiến đăng ký hiến máu",
            $"Nhóm {group} · {OfferRules.SlotOf(offer.Slot).Text} {offer.PreferredDate:dd/MM}. Mở để xác nhận lịch.",
            offer.Id);

        return ToMine(offer, hospital.Name, now);
    }

    public async Task<List<MyOfferDto>> MineAsync(Guid userId, CancellationToken ct = default)
    {
        var donor = await DonorOfUserAsync(userId, ct);
        var now = DateTimeOffset.Now;

        var rows = await _db.DonationOffers
            .Where(o => o.DonorId == donor.Id)
            .OrderByDescending(o => o.CreatedAt)
            .Take(10)
            .Select(o => new { Offer = o, HospitalName = o.Hospital.Name })
            .ToListAsync(ct);

        return rows.Select(r => ToMine(r.Offer, r.HospitalName, now)).ToList();
    }

    public async Task<MyOfferDto> CancelByDonorAsync(Guid userId, Guid offerId, CancellationToken ct = default)
    {
        var donor = await DonorOfUserAsync(userId, ct);
        var now = DateTimeOffset.Now;

        // Dang ky cua nguoi khac: "khong tim thay" (chong IDOR).
        var offer = await _db.DonationOffers.Include(o => o.Hospital)
                        .FirstOrDefaultAsync(o => o.Id == offerId && o.DonorId == donor.Id, ct)
                    ?? throw new KeyNotFoundException("Khong tim thay dang ky nay.");

        if (OfferRules.Effective(offer.Status, offer.WindowEnd, now) is not (OfferStatus.Pending or OfferStatus.Accepted))
            throw new InvalidOperationException("Dang ky nay da ket thuc, khong huy duoc.");

        bool wasAccepted = offer.Status == OfferStatus.Accepted;
        offer.Status = OfferStatus.Cancelled;
        offer.ClosedAt = now;
        await SaveOfferAsync(ct);

        if (wasAccepted)
        {
            string group = BloodTestService.Format(donor.BloodGroup, donor.RhFactor);
            QueueHospital(offer.HospitalId, "Người hiến hủy lịch hẹn",
                $"Nhóm {group}, hẹn {offer.ScheduledAt?.ToLocalTime():HH:mm dd/MM} - người hiến đã hủy.", offer.Id);
        }

        return ToMine(offer, offer.Hospital.Name, now);
    }

    private static MyOfferDto ToMine(DonationOffer o, string hospitalName, DateTimeOffset now)
    {
        var status = OfferRules.Effective(o.Status, o.WindowEnd, now);
        return new MyOfferDto
        {
            Id = o.Id,
            HospitalId = o.HospitalId,
            HospitalName = hospitalName,
            PreferredDate = o.PreferredDate,
            Slot = o.Slot,
            SlotText = OfferRules.SlotOf(o.Slot).Text,
            Status = status.ToString(),
            ScheduledAt = o.ScheduledAt,
            DeclineReasonText = OfferRules.DescribeReason(o.DeclineReason),
            CreatedAt = o.CreatedAt,
            CanCancel = status is OfferStatus.Pending or OfferStatus.Accepted
        };
    }

    // =================================================================
    // PHIA BENH VIEN
    // =================================================================

    /// <param name="hospitalScope">Null = quan tri vien (moi benh vien).</param>
    public async Task<List<InboxOfferDto>> InboxAsync(Guid? hospitalScope, CancellationToken ct = default)
    {
        var now = DateTimeOffset.Now;
        var recent = now.AddDays(-2);

        var rows = await _db.DonationOffers
            .Where(o => hospitalScope == null || o.HospitalId == hospitalScope)
            .Where(o => o.Status == OfferStatus.Pending || o.Status == OfferStatus.Accepted
                     || (o.Status == OfferStatus.Completed && o.ClosedAt >= recent))
            .Select(o => new
            {
                Offer = o,
                Donor = o.Donor,
                User = _db.Users.Where(u => u.Id == o.Donor.UserId)
                    .Select(u => new { u.FullName, u.PhoneNumber }).FirstOrDefault(),
                Donations = _db.Donations.Count(x => x.DonorId == o.DonorId),
                Tested = o.DonationId != null
                         && _db.Donations.Any(x => x.Id == o.DonationId && x.TestedAt != null)
            })
            .ToListAsync(ct);

        // Pending qua khung gio: chi la "het han", khong con viec gi de lam.
        rows = rows.Where(r => OfferRules.Effective(r.Offer.Status, r.Offer.WindowEnd, now) != OfferStatus.Expired)
                   .ToList();

        // Yeu cau dang mo (mau toan phan) cua cac benh vien lien quan - de
        // chon "tinh vao yeu cau" luc Da hien.
        var hospitalIds = rows.Select(r => r.Offer.HospitalId).Distinct().ToList();
        var openRequests = await _db.BloodRequests
            .Where(r => hospitalIds.Contains(r.HospitalId)
                     && r.Status == RequestStatus.Open
                     && r.Component == BloodComponent.WholeBlood
                     && r.UnitsFulfilled < r.UnitsNeeded)
            .OrderBy(r => r.Deadline)
            .ToListAsync(ct);

        // Mot truy van cho ca hop thu (khong hoi tung dong).
        var donorIds = rows.Select(r => r.Offer.DonorId).Distinct().ToList();
        var onTheWaySet = (await _db.Calls
                .Where(c => donorIds.Contains(c.DonorId) && c.ResponseStatus == CallResponseStatus.Accepted
                         && c.CallRound.BloodRequest.Status == RequestStatus.Open)
                .Select(c => c.DonorId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var result = new List<InboxOfferDto>(rows.Count);
        foreach (var r in rows)
        {
            var o = r.Offer;
            var d = r.Donor;
            var status = OfferRules.Effective(o.Status, o.WindowEnd, now);

            string? problem = null;
            if (status is OfferStatus.Pending or OfferStatus.Accepted)
            {
                var date = o.ScheduledAt is { } s ? DateOnly.FromDateTime(s.LocalDateTime) : o.PreferredDate;
                problem = ProfileProblem(d, date, o.ScheduledAt ?? o.WindowStart);
                if (problem is null && onTheWaySet.Contains(d.Id))
                    problem = "Nguoi hien dang tren duong toi mot ca cap cuu.";
            }

            int age = now.Year - d.DateOfBirth.Year;
            if (d.DateOfBirth.AddYears(age) > DateOnly.FromDateTime(now.LocalDateTime)) age--;

            result.Add(new InboxOfferDto
            {
                Id = o.Id,
                DonorId = d.Id,
                // Nguoi hien tu dang ky voi benh vien nay: ten + so dien thoai
                // de xep lich (man dang ky da bao truoc cho ho).
                DonorName = r.User?.FullName ?? "ND-" + d.Id.ToString()[..8].ToUpperInvariant(),
                DonorPhone = r.User?.PhoneNumber,
                BloodGroupText = BloodTestService.Format(d.BloodGroup, d.RhFactor),
                BloodGroupVerified = d.BloodGroupVerifiedAt is not null,
                Age = age,
                DonationCount = r.Donations,
                PreferredDate = o.PreferredDate,
                Slot = o.Slot,
                SlotText = OfferRules.SlotOf(o.Slot).Text,
                WindowStart = o.WindowStart,
                WindowEnd = o.WindowEnd,
                Status = status.ToString(),
                ScheduledAt = o.ScheduledAt,
                CreatedAt = o.CreatedAt,
                EligibleNow = problem is null,
                IneligibleReason = problem,
                DonationId = o.DonationId,
                BloodTestRecorded = r.Tested,
                CompatibleRequests = status == OfferStatus.Accepted
                    ? openRequests
                        .Where(q => q.HospitalId == o.HospitalId
                                 && BloodComponents.CanReceive(q.Component, q.BloodGroup, q.RhFactor, d.BloodGroup, d.RhFactor))
                        .Select(q => new OfferRequestOptionDto
                        {
                            RequestId = q.Id,
                            BloodGroupText = BloodTestService.Format(q.BloodGroup, q.RhFactor),
                            UnitsRemaining = q.UnitsNeeded - q.UnitsFulfilled,
                            Priority = q.Priority.ToString(),
                            Deadline = q.Deadline
                        }).ToList()
                    : new List<OfferRequestOptionDto>()
            });
        }

        // Viec can lam truoc: cho xac nhan, roi da hen (gio som truoc), roi da xong.
        return result
            .OrderBy(x => x.Status switch { "Pending" => 0, "Accepted" => 1, _ => 2 })
            .ThenBy(x => x.ScheduledAt ?? x.WindowStart)
            .ToList();
    }

    private async Task<DonationOffer> LoadForHospitalAsync(Guid offerId, Guid? scope, CancellationToken ct)
    {
        var offer = await _db.DonationOffers
            .Include(o => o.Donor)
            .Include(o => o.Hospital)
            .FirstOrDefaultAsync(o => o.Id == offerId, ct);

        // Dang ky cua benh vien khac: 404, khong de lo dang ky nao ton tai.
        if (offer is null || (scope is { } mine && offer.HospitalId != mine))
            throw new KeyNotFoundException("Khong tim thay dang ky nay.");
        return offer;
    }

    public async Task<OfferActionResultDto> AcceptAsync(
        Guid offerId, Guid? scope, DateTimeOffset? scheduledAt, Guid? userId, CancellationToken ct = default)
    {
        var offer = await LoadForHospitalAsync(offerId, scope, ct);
        var now = DateTimeOffset.Now;

        if (OfferRules.Effective(offer.Status, offer.WindowEnd, now) != OfferStatus.Pending)
            throw new InvalidOperationException(offer.Status == OfferStatus.Pending
                ? "Da qua khung gio nguoi hien dang ky."
                : "Dang ky nay khong con cho xac nhan.");

        // Mac dinh: dau khung gio; neu khung da bat dau thi lam tron len 15 phut toi.
        var at = scheduledAt ?? (offer.WindowStart > now ? offer.WindowStart : RoundUp(now, 15));
        if (at < offer.WindowStart || at > offer.WindowEnd)
            throw new ArgumentException("Gio hen phai nam trong khung gio nguoi hien da chon.");
        if (at < now.AddMinutes(-5))
            throw new ArgumentException("Gio hen da qua.");

        var problem = ProfileProblem(offer.Donor, DateOnly.FromDateTime(at.LocalDateTime), at)
                      ?? await BusyProblemAsync(offer.DonorId, offer.Id, now, ct);
        if (problem is not null)
            throw new InvalidOperationException(ToStaffText(problem));

        offer.Status = OfferStatus.Accepted;
        offer.ScheduledAt = at;
        offer.RespondedAt = now;
        offer.RespondedByUserId = userId;
        await SaveOfferAsync(ct);

        QueueDonor(offer.DonorId, "Bệnh viện đã nhận lịch hiến máu",
            $"{offer.Hospital.Name} hẹn bạn lúc {at.ToLocalTime():HH:mm} ngày {at.ToLocalTime():dd/MM}. Cảm ơn bạn!",
            offer.Id);

        return Result(offer, "Da nhan lich hien mau.");
    }

    public async Task<OfferActionResultDto> DeclineAsync(
        Guid offerId, Guid? scope, string reasonCode, Guid? userId, CancellationToken ct = default)
    {
        if (!OfferRules.IsValidReason(reasonCode))
            throw new ArgumentException("Ly do tu choi khong hop le.");

        var offer = await LoadForHospitalAsync(offerId, scope, ct);
        var now = DateTimeOffset.Now;

        if (OfferRules.Effective(offer.Status, offer.WindowEnd, now) is not (OfferStatus.Pending or OfferStatus.Accepted))
            throw new InvalidOperationException("Dang ky nay da ket thuc.");

        bool wasAccepted = offer.Status == OfferStatus.Accepted;
        offer.Status = OfferStatus.Declined;
        offer.DeclineReason = OfferRules.NormalizeReason(reasonCode);
        offer.ClosedAt = now;
        offer.RespondedAt ??= now;
        offer.RespondedByUserId ??= userId;
        await SaveOfferAsync(ct);

        string reasonText = OfferRules.DescribeReason(offer.DeclineReason)!;
        QueueDonor(offer.DonorId,
            wasAccepted ? "Bệnh viện hủy lịch hẹn hiến máu" : "Bệnh viện chưa nhận được lịch hiến máu",
            $"{offer.Hospital.Name}: {reasonText}. Cảm ơn bạn đã đăng ký!",
            offer.Id);

        return Result(offer, "Da tu choi dang ky.");
    }

    public async Task<OfferActionResultDto> CompleteAsync(
        Guid offerId, Guid? scope, Guid? bloodRequestId, Guid? userId, CancellationToken ct = default)
    {
        var offer = await LoadForHospitalAsync(offerId, scope, ct);
        var now = DateTimeOffset.Now;
        var today = DateOnly.FromDateTime(now.LocalDateTime);

        if (offer.Status != OfferStatus.Accepted)
            throw new InvalidOperationException("Chi danh dau Da hien cho lich da hen.");

        var donor = offer.Donor;

        // Giua luc hen va luc den, nguoi hien co the vua hien o noi khac.
        if (NextEligibleDate(donor) is { } next && next > today)
            throw new InvalidOperationException(
                $"Nguoi hien da hien ngay {donor.LastDonationDate:dd/MM/yyyy}, chua du gian cach (hien lai tu {next:dd/MM/yyyy}).");

        // Cung dieu kien voi nguoi tu den: sau luc hen ho co the vua bi tam
        // hoan, hoac vua nhan mot loi goi khan.
        if (ProfileProblem(donor, today, now) is { } unfit)
            throw new InvalidOperationException(ToStaffText(unfit));
        if (await _db.Calls.AnyAsync(c => c.DonorId == donor.Id
                && c.ResponseStatus == CallResponseStatus.Accepted
                && c.CallRound.BloodRequest.Status == RequestStatus.Open, ct))
            throw new InvalidOperationException("Nguoi hien dang nhan mot loi goi khan - xac nhan Da hien theo loi goi do.");

        // Lan hien tu dang ky la mau toan phan (dung chung voi nguoi tu den - tinh nang D).
        var request = await WholeBloodDonation.LoadTargetAsync(_db, bloodRequestId, offer.HospitalId, donor, ct);
        var donation = WholeBloodDonation.Record(_db, donor, offer.HospitalId, request, now);

        offer.Status = OfferStatus.Completed;
        offer.ClosedAt = now;
        offer.DonationId = donation.Id;
        offer.BloodRequestId = request?.Id;
        await SaveOfferAsync(ct);

        var res = Result(offer, request is null
            ? "Da ghi nhan lan hien."
            : $"Da ghi nhan lan hien va tinh vao yeu cau {BloodTestService.Format(request.BloodGroup, request.RhFactor)}.");
        res.DonationId = donation.Id;
        res.CountedTowardRequest = request is not null;
        res.RequestStatus = request?.Status.ToString();
        return res;
    }

    public async Task<OfferActionResultDto> NoShowAsync(Guid offerId, Guid? scope, CancellationToken ct = default)
    {
        var offer = await LoadForHospitalAsync(offerId, scope, ct);
        var now = DateTimeOffset.Now;

        if (offer.Status != OfferStatus.Accepted)
            throw new InvalidOperationException("Chi danh dau Khong den cho lich da hen.");
        if (offer.ScheduledAt is { } at && at > now)
            throw new InvalidOperationException($"Chua toi gio hen ({at.ToLocalTime():HH:mm dd/MM}).");

        offer.Status = OfferStatus.NoShow;
        offer.ClosedAt = now;
        await SaveOfferAsync(ct);

        return Result(offer, "Da danh dau khong den.");
    }

    /// <summary>
    /// Nguoi hien vua hien xong (loi goi khan / tu den): dong dang ky con mo
    /// ma ngay hen roi vao thoi gian phai nghi, khong thi no treo o hop thu
    /// benh vien va ho van cho mot nguoi khong hien duoc. Goi SAU khi da cap
    /// nhat LastDonationDate, TRUOC SaveChanges (cung mot giao dich voi lan
    /// hien). Tra ve cac lich DA HEN vua dong, de bao benh vien do.
    /// </summary>
    public static async Task<List<DonationOffer>> CloseAfterDonationAsync(
        AppDbContext db, Donor donor, DateTimeOffset now, CancellationToken ct)
    {
        var next = NextEligibleDate(donor);
        var open = (await db.DonationOffers
                .Where(o => o.DonorId == donor.Id
                         && (o.Status == OfferStatus.Pending || o.Status == OfferStatus.Accepted))
                .ToListAsync(ct))
            .Where(o => next > o.PreferredDate)
            .ToList();

        var booked = open.Where(o => o.Status == OfferStatus.Accepted
                                  && OfferRules.IsActive(o.Status, o.WindowEnd, now)).ToList();
        foreach (var o in open)
        {
            o.Status = OfferStatus.Cancelled;
            o.DeclineReason = OfferRules.AlreadyDonated;
            o.ClosedAt = now;
        }
        return booked;
    }

    /// <summary>
    /// Don dep dinh ky (ExpiryCleanupService): Pending qua khung gio -> Expired.
    /// Mot cau UPDATE tren may chu; phan doc da tu coi la het han roi.
    /// </summary>
    public static async Task<int> ExpireStaleAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        int pending = await db.DonationOffers
            .Where(o => o.Status == OfferStatus.Pending && o.WindowEnd <= now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OfferStatus.Expired)
                .SetProperty(o => o.ClosedAt, now), ct);

        // Lich da hen qua khung gio + 12 gio ma benh vien khong danh dau
        // Da hien / Khong den: dong lai de nguoi hien dang ky duoc lan sau.
        var acceptedCutoff = now - OfferRules.AcceptedGrace;
        int accepted = await db.DonationOffers
            .Where(o => o.Status == OfferStatus.Accepted && o.WindowEnd <= acceptedCutoff)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, OfferStatus.Expired)
                .SetProperty(o => o.ClosedAt, now), ct);

        return pending + accepted;
    }

    // =================================================================

    private static OfferActionResultDto Result(DonationOffer o, string message) => new()
    {
        Id = o.Id,
        Status = o.Status.ToString(),
        ScheduledAt = o.ScheduledAt,
        Message = message
    };

    /// <summary>Ly do viet cho nguoi hien ("Ban...") doi sang loi cho nhan vien.</summary>
    private static string ToStaffText(string donorText) =>
        donorText.StartsWith("Ban ", StringComparison.Ordinal)
            ? "Nguoi hien " + donorText[4..]
            : donorText;

    private static DateTimeOffset RoundUp(DateTimeOffset t, int minutes)
    {
        long step = TimeSpan.FromMinutes(minutes).Ticks;
        long ticks = (t.Ticks + step - 1) / step * step;
        return new DateTimeOffset(ticks, t.Offset);
    }

    private async Task SaveOfferAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (DbWriteConflicts.IsWriteConflict(e))
        {
            throw new InvalidOperationException("Dang ky vua duoc cap nhat o noi khac, hay tai lai man hinh.");
        }
    }

    // ---- Thong bao chay nen: Firebase cham / loi khong lam hong thao tac ----

    internal static IReadOnlyDictionary<string, string> Data(Guid offerId) =>
        new Dictionary<string, string> { ["type"] = "offer", ["offerId"] = offerId.ToString() };

    private void QueueHospital(Guid hospitalId, string title, string body, Guid offerId) =>
        RunInBackground(n => n.NotifyHospitalAsync(hospitalId, title, body, Data(offerId), CancellationToken.None));

    private void QueueDonor(Guid donorId, string title, string body, Guid offerId) =>
        RunInBackground(n => n.NotifyDonorAsync(donorId, title, body, Data(offerId), CancellationToken.None));

    private void RunInBackground(Func<INotificationSender, Task> work)
    {
        var job = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await work(scope.ServiceProvider.GetRequiredService<INotificationSender>());
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Khong gui duoc thong bao dang ky hien");
            }
        });
        BackgroundWork = BackgroundWork.IsCompleted ? job : Task.WhenAll(BackgroundWork, job);
    }
}
