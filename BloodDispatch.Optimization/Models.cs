using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Optimization;

// =====================================================================
// Cac kieu du lieu dau vao / dau ra cua bo giai.
// Du an Optimization chi phu thuoc Domain, khong biet gi ve EF Core
// hay co so du lieu - nho vay bo mo phong va API dung chung duoc.
// =====================================================================

/// <summary>Mot ung vien duoc dua vao bo giai.</summary>
public sealed class DonorCandidate
{
    public required Guid DonorId { get; init; }
    public required string DisplayName { get; init; }

    public required BloodGroup BloodGroup { get; init; }
    public required RhFactor RhFactor { get; init; }

    public required double DistanceMeters { get; init; }

    /// <summary>Thoi gian di chuyen toi benh vien. Giai doan sau lay tu OSRM.</summary>
    public required int TravelTimeMinutes { get; init; }

    /// <summary>So tuan ke tu lan hien gan nhat. int.MaxValue neu chua tung hien.</summary>
    public required int WeeksSinceLastDonation { get; init; }

    /// <summary>So loi goi da nhan trong 30 ngay qua.</summary>
    public required int RecentCallCount { get; init; }

    public required bool IsAvailable { get; init; }
    public required bool HealthEligible { get; init; }
    public required int Age { get; init; }
    public required decimal WeightKg { get; init; }

    /// <summary>
    /// Gioi tinh - dung de chon nguong can nang toi thieu (rang buoc C4).
    /// Mac dinh Other: ap nguong 45 kg, la muc chat hon nen an toan.
    /// </summary>
    public Gender Gender { get; init; } = Gender.Other;

    /// <summary>
    /// Lich su phan hoi - dau vao cua mo hinh hoc may. Khong bat buoc:
    /// de null thi coi nhu nguoi moi, va cong thuc heuristic khong dung toi.
    /// </summary>
    public DonorHistory? History { get; init; }

    /// <summary>
    /// q_i - xac suat nguoi nay DAT kham sang loc tai cho khi da den (muc
    /// 6.9). Nguoi nhan loi chua chac hien duoc: ca Cho Ray 6 nguoi den chi
    /// 3 nguoi dat. Rang buoc C6 dung p_i * q_i thay cho p_i.
    ///
    /// Mac dinh 1,0 = khong tinh (hanh vi cu). Bo mo phong de nguyen 1,0 nen
    /// ket qua mo phong da bao cao khong doi. API chi dat gia tri khac khi
    /// bat Dispatch:ScreeningPass:Enabled.
    /// </summary>
    public double ScreeningPassProbability { get; init; } = 1.0;

    /// <summary>
    /// g_i - do tin cay cua nhom mau (tinh nang B). Nhom mau da duoc benh
    /// vien xet nghiem xac minh: 1,0. Con tu khai: nho hon 1 vi nguoi khai
    /// co the nho sai - don vi mau sai nhom khong dung duoc cho benh nhan.
    /// Rang buoc C6 dung p_i * q_i * g_i.
    ///
    /// Mac dinh 1,0 = khong tinh (hanh vi cu, bo mo phong giu nguyen). API
    /// dat gia tri khac khi bat Dispatch:GroupVerification:Enabled.
    /// </summary>
    public double BloodGroupConfidence { get; init; } = 1.0;

    /// <summary>
    /// Che pham da hien lan gan nhat (muc 6.4) - quyet dinh gian cach toi
    /// thieu (TT26 Dieu 6 khoan 4). Null = khong ro, tinh nhu mau toan phan.
    /// </summary>
    public BloodComponent? LastDonationComponent { get; init; }
}

/// <summary>Mot yeu cau mau can dieu phoi.</summary>
public sealed class BloodRequestInput
{
    public required Guid RequestId { get; init; }
    public required string HospitalName { get; init; }
    public required BloodGroup BloodGroup { get; init; }
    public required RhFactor RhFactor { get; init; }
    public required int UnitsNeeded { get; init; }
    public required DateTimeOffset Deadline { get; init; }
    public required RequestPriority Priority { get; init; }

    /// <summary>Che pham can (muc 6.4). Mac dinh mau toan phan: hanh vi cu.</summary>
    public BloodComponent Component { get; init; } = BloodComponent.WholeBlood;
}

/// <summary>Tham so cua bai toan toi uu.</summary>
public sealed class SolverOptions
{
    // --- Rang buoc cung ---
    /// <summary>Gian cach sau lan hien mau toan phan / hong cau (TT26 Dieu 6 khoan 1: 12 tuan).</summary>
    public int MinGapDays { get; init; } = 84;

    /// <summary>Gian cach sau lan gan tach tieu cau / huyet tuong (TT26 Dieu 6 khoan 2: 02 tuan).</summary>
    public int MinApheresisGapDays { get; init; } = 14;
    public int MinAge { get; init; } = 18;
    public int MaxAge { get; init; } = 60;

    /// <summary>
    /// Can nang toi thieu de hien mau toan phan - Dieu 4, Thong tu
    /// 26/2013/TT-BYT: nam it nhat 45 kg, nu it nhat 42 kg.
    /// MinWeightKg ap cho nam va gioi tinh Other (thong tu khong quy dinh
    /// rieng nen dung muc chat hon).
    /// </summary>
    public decimal MinWeightKg { get; init; } = 45m;
    public decimal MinWeightKgFemale { get; init; } = 42m;

    /// <summary>Nguong can nang toi thieu ap cho mot gioi tinh.</summary>
    public decimal MinWeightFor(Gender gender) =>
        gender == Gender.Female ? MinWeightKgFemale : MinWeightKg;

    /// <summary>Thoi gian chuan bi va thuc hien hien mau.</summary>
    public int PrepMinutes { get; init; } = 45;

    /// <summary>Tran so loi goi trong mot dot (rang buoc C5).</summary>
    public int MaxCallsPerRound { get; init; } = 30;

    /// <summary>So loi goi toi da cho mot nguoi trong 30 ngay.</summary>
    public int MaxCallsPer30Days { get; init; } = 3;

    /// <summary>
    /// Bat / tat rang buoc C5a (tran so loi goi trong 30 ngay).
    /// Mac dinh BAT - dung voi mo hinh trong bao cao va toan bo ket qua mo
    /// phong. Tat thi nguoi bi goi nhieu van duoc xet, nhung thanh phan
    /// met moi trong ham chi phi (so loi goi 30 ngay / MaxCallsPer30Days)
    /// van giu nguyen nen bo giai van uu tien nguoi it bi lam phien.
    /// </summary>
    public bool EnforceCallLimit { get; init; } = true;

    /// <summary>
    /// Nguoi hien duoc CHI DINH: neu ho qua het rang buoc cung thi bo giai
    /// BAT BUOC chon (them rang buoc x_i = 1), phan con lai van toi uu nhu
    /// thuong. Nguoi khong qua rang buoc cung van bi loai - chi dinh khong
    /// bao gio vuot qua rang buoc y te. Mac dinh rong; chi dung khi demo.
    /// </summary>
    public IReadOnlySet<Guid> PinnedDonorIds { get; init; } = new HashSet<Guid>();

    /// <summary>Bac 1 cua thang leo thang: chi goi dung nhom mau cua benh nhan.</summary>
    public bool SameBloodGroupOnly { get; init; } = false;

    // --- Ham muc tieu ---
    /// <summary>He so an toan cua rang buoc ky vong (C6).
    /// Phan hoi la ngau nhien nen ky vong bang dung n chi cho xac suat du ~50%.</summary>
    public double Alpha { get; init; } = 1.5;

    public double L1Fatigue { get; init; } = 1.5;
    public double L2Rarity { get; init; } = 2.0;
    public double L3Distance { get; init; } = 1.0;
    public double L4Unavailable { get; init; } = 2.5;

    public double TravelReferenceMinutes { get; init; } = 30;

    public double TimeLimitSeconds { get; init; } = 5.0;

    /// <summary>
    /// Ban sao voi he so an toan khac. Dung khi so sanh cac muc alpha:
    /// alpha duoc chon luc xac suat con bi thoi phong (cong thuc tay uoc
    /// luong cao gap khoang 2,2 lan thuc te), nen khi xac suat da trung thuc
    /// thi can danh gia lai.
    /// </summary>
    public SolverOptions WithAlpha(double alpha) => Copy(alpha, L2Rarity);

    /// <summary>
    /// Ban sao voi trong so phat do quy hiem (L2) khac. Xac suat hoc may
    /// phan hoa ro hon cong thuc tay, nen bo giai de "doi" do quy hiem lay
    /// xac suat cao hon - can L2 lon hon de giu nhom O cho dung cho.
    /// </summary>
    public SolverOptions WithRarity(double l2) => Copy(Alpha, l2);

    /// <summary>Ban sao voi rang buoc C5a bat hoac tat.</summary>
    public SolverOptions WithCallLimit(bool enforce) => Copy(Alpha, L2Rarity, enforce);

    /// <summary>Ban sao voi danh sach nguoi hien duoc chi dinh bat buoc goi.</summary>
    public SolverOptions WithPinned(IReadOnlySet<Guid> donorIds) =>
        Copy(Alpha, L2Rarity, pinned: donorIds);

    private SolverOptions Copy(
        double alpha, double l2,
        bool? enforceCallLimit = null,
        IReadOnlySet<Guid>? pinned = null) => new()
        {
            MinGapDays = MinGapDays,
            MinApheresisGapDays = MinApheresisGapDays,
            MinAge = MinAge,
            MaxAge = MaxAge,
            MinWeightKg = MinWeightKg,
            MinWeightKgFemale = MinWeightKgFemale,
            PrepMinutes = PrepMinutes,
            MaxCallsPerRound = MaxCallsPerRound,
            MaxCallsPer30Days = MaxCallsPer30Days,
            EnforceCallLimit = enforceCallLimit ?? EnforceCallLimit,
            PinnedDonorIds = pinned ?? PinnedDonorIds,
            SameBloodGroupOnly = SameBloodGroupOnly,
            Alpha = alpha,
            L1Fatigue = L1Fatigue,
            L2Rarity = l2,
            L3Distance = L3Distance,
            L4Unavailable = L4Unavailable,
            TravelReferenceMinutes = TravelReferenceMinutes,
            TimeLimitSeconds = TimeLimitSeconds
        };

    /// <summary>Ca cang khan thi he so an toan cang cao va tran goi cang rong.</summary>
    public static SolverOptions ForPriority(RequestPriority p, bool sameGroupOnly = false) => p switch
    {
        RequestPriority.Critical => new SolverOptions
        { Alpha = 2.2, MaxCallsPerRound = 50, SameBloodGroupOnly = sameGroupOnly },
        RequestPriority.Urgent => new SolverOptions
        { Alpha = 1.8, MaxCallsPerRound = 40, SameBloodGroupOnly = sameGroupOnly },
        _ => new SolverOptions
        { Alpha = 1.5, MaxCallsPerRound = 30, SameBloodGroupOnly = sameGroupOnly }
    };
}

/// <summary>Ly do mot ung vien bi loai boi rang buoc cung.</summary>
public enum ExclusionReason
{
    None = 0,
    BloodIncompatible = 1,
    DonationGapNotMet = 2,
    CannotArriveInTime = 3,
    HealthNotEligible = 4,
    AgeOutOfRange = 5,
    UnderWeight = 6,
    CallLimitReached = 7
}

/// <summary>Mot ung vien da duoc cham diem, kem phan ra tung thanh phan chi phi.</summary>
public sealed class ScoredCandidate
{
    public required DonorCandidate Donor { get; init; }
    public required double Probability { get; init; }
    public required double Cost { get; init; }

    public required double FatigueTerm { get; init; }
    public required double RarityTerm { get; init; }
    public required double DistanceTerm { get; init; }
    public required double AvailabilityTerm { get; init; }

    /// <summary>
    /// So don vi ky vong thu duoc tu nguoi nay: p_i * q_i (nhan loi VA dat
    /// kham). Voi q_i = 1 dung bang Probability - nhan voi 1,0 khong lam
    /// sai so dau phay dong, nen ket qua cu giu nguyen tung bit.
    /// </summary>
    public double ExpectedYield =>
        Probability * Donor.ScreeningPassProbability * Donor.BloodGroupConfidence;

    /// <summary>Ly do lua chon, hien thi tren man hinh De xuat goi.</summary>
    public string Explain()
    {
        var parts = new List<string>
        {
            $"cach {Donor.DistanceMeters / 1000:F1} km",
            $"{Donor.TravelTimeMinutes} phut di chuyen"
        };

        if (Donor.WeeksSinceLastDonation == int.MaxValue)
            parts.Add("chua tung hien");
        else
            parts.Add($"{Donor.WeeksSinceLastDonation} tuan tu lan hien truoc");

        parts.Add($"xac suat phan hoi {Probability:P0}");

        // Chi hien khi bat q_i: tat thi chuoi giai thich giu nguyen nhu cu.
        if (Donor.ScreeningPassProbability < 1.0)
            parts.Add($"kha nang dat kham {Donor.ScreeningPassProbability:P0}");

        // Chi hien khi bat g_i (tinh nang B).
        if (Donor.BloodGroupConfidence < 1.0)
            parts.Add($"nhom mau tu khai, chua xac minh (tinh {Donor.BloodGroupConfidence:P0})");

        if (Donor.RecentCallCount > 0)
            parts.Add($"da goi {Donor.RecentCallCount} lan trong 30 ngay");
        if (RarityTerm > 0)
            parts.Add("dung nhom mau quy hon");
        if (!Donor.IsAvailable)
            parts.Add("da tat trang thai san sang");

        return string.Join(", ", parts);
    }
}

/// <summary>Ket qua mot lan giai.</summary>
public sealed class DispatchResult
{
    public required bool IsFeasible { get; init; }
    public required string SolverStatus { get; init; }
    public required int SolverDurationMs { get; init; }

    public required int CandidatePoolSize { get; init; }
    public required int EligibleCount { get; init; }

    public required IReadOnlyList<ScoredCandidate> Selected { get; init; }
    public required IReadOnlyList<ScoredCandidate> NotSelected { get; init; }

    /// <summary>So ung vien bi loai theo tung ly do - dung cho man hinh bao khong kha thi.</summary>
    public required IReadOnlyDictionary<ExclusionReason, int> ExclusionBreakdown { get; init; }

    public required double ExpectedUnits { get; init; }
    public required double RequiredExpectedUnits { get; init; }

    /// <summary>
    /// true = bai toan goc khong kha thi, Selected la nghiem cua bai toan
    /// da NOI rang buoc C6 (xem DispatchSolver.SolveBestEffort).
    /// Khi do IsFeasible van la false.
    /// </summary>
    public bool IsRelaxed { get; init; }

    /// <summary>Tong chi phi cua tap duoc chon.</summary>
    public double TotalCost => Selected.Sum(s => s.Cost);
}