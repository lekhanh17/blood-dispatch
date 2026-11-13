using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Optimization;

// =====================================================================
// DAC TRUNG DAU VAO CUA MO HINH DU DOAN XAC SUAT PHAN HOI
//
// Mot ham Build() duy nhat dung cho CA hai noi:
//   - Luc huan luyen (bo mo phong dung tu file calls.csv)
//   - Luc du doan   (bo giai that, trong API)
// Neu hai noi tinh dac trung khac nhau du chi mot chut (vd. don vi km
// va met) thi mo hinh se du doan sai ma khong bao loi - gom ve mot cho
// la cach chac chan nhat de tranh.
//
// Chi dung thong tin CO SAN luc goi. Khong co Trait, Engagement hay bat
// cu thu gi chi the gioi mo phong moi biet.
// =====================================================================

/// <summary>
/// Lich su tuong tac cua mot nguoi hien, tinh tu bang Calls (API) hoac tu
/// trang thai SimDonor (mo phong). Null nghia la nguoi moi, chua co lich su.
/// </summary>
public sealed class DonorHistory
{
    public int PrevCalls { get; init; }
    public int PrevAccepts { get; init; }
    public int PrevDeclines { get; init; }

    /// <summary>So lan im lang den het han.</summary>
    public int PrevIgnores { get; init; }

    /// <summary>0 chua co, 1 dong y, 2 tu choi, 3 im lang.</summary>
    public int LastOutcome { get; init; }

    public double? DaysSinceLastCall { get; init; }
    public double? DaysSinceLastAccept { get; init; }

    public static readonly DonorHistory Empty = new();
}

/// <summary>
/// Mot dong dau vao cua ML.NET. Ten thuoc tinh chinh la ten cot;
/// Label chi dung khi huan luyen.
/// </summary>
public sealed class ResponseFeatures
{
    /// <summary>Nhan: nguoi do co dong y khong (chi dung khi huan luyen).</summary>
    public bool Label { get; set; }

    // ---- Lan goi ----
    public float TravelMinutes { get; set; }
    public float DistanceKm { get; set; }
    public float Hour { get; set; }
    public float HourSin { get; set; }
    public float HourCos { get; set; }
    public float Month { get; set; }
    public float MonthSin { get; set; }
    public float MonthCos { get; set; }
    public float IsCritical { get; set; }
    public float IsUrgent { get; set; }

    // ---- Nguoi hien ----
    public float Age { get; set; }
    public float NeverDonated { get; set; }
    public float WeeksSinceDonation { get; set; }
    public float RecentCalls30d { get; set; }

    // ---- Lich su phan hoi ----
    public float PrevCalls { get; set; }
    public float PrevAccepts { get; set; }
    public float PrevDeclines { get; set; }
    public float PrevIgnores { get; set; }
    public float SmoothedAcceptRate { get; set; }
    public float LastAccepted { get; set; }
    public float LastDeclined { get; set; }
    public float LastIgnored { get; set; }
    public float DaysSinceLastCall { get; set; }
    public float DaysSinceLastAccept { get; set; }

    /// <summary>Ten cac cot dac trung, dung cho buoc Concatenate cua ML.NET.</summary>
    public static readonly string[] FeatureNames =
    {
        nameof(TravelMinutes), nameof(DistanceKm),
        nameof(Hour), nameof(HourSin), nameof(HourCos),
        nameof(Month), nameof(MonthSin), nameof(MonthCos),
        nameof(IsCritical), nameof(IsUrgent),
        nameof(Age), nameof(NeverDonated), nameof(WeeksSinceDonation), nameof(RecentCalls30d),
        nameof(PrevCalls), nameof(PrevAccepts), nameof(PrevDeclines), nameof(PrevIgnores),
        nameof(SmoothedAcceptRate),
        nameof(LastAccepted), nameof(LastDeclined), nameof(LastIgnored),
        nameof(DaysSinceLastCall), nameof(DaysSinceLastAccept)
    };

    /// <summary>Gia tri thay the khi chua tung goi / chua tung dong y.</summary>
    private const float NoEventDays = 180f;

    public static ResponseFeatures Build(
        DonorCandidate d, BloodRequestInput r, DateTimeOffset now, bool? label = null)
    {
        var h = d.History ?? DonorHistory.Empty;

        int evaluated = h.PrevAccepts + h.PrevDeclines + h.PrevIgnores;
        bool never = d.WeeksSinceLastDonation == int.MaxValue;

        // Gio va thang la dai luong vong (23h sat 0h, thang 12 sat thang 1)
        // nen ma hoa them bang sin/cos de mo hinh tuyen tinh dung duoc.
        double hourAngle = 2 * Math.PI * now.Hour / 24.0;
        double monthAngle = 2 * Math.PI * (now.Month - 1) / 12.0;

        return new ResponseFeatures
        {
            Label = label ?? false,

            TravelMinutes = d.TravelTimeMinutes,
            DistanceKm = (float)(d.DistanceMeters / 1000.0),
            Hour = now.Hour,
            HourSin = (float)Math.Sin(hourAngle),
            HourCos = (float)Math.Cos(hourAngle),
            Month = now.Month,
            MonthSin = (float)Math.Sin(monthAngle),
            MonthCos = (float)Math.Cos(monthAngle),
            IsCritical = r.Priority == RequestPriority.Critical ? 1f : 0f,
            IsUrgent = r.Priority == RequestPriority.Urgent ? 1f : 0f,

            Age = d.Age,
            NeverDonated = never ? 1f : 0f,
            WeeksSinceDonation = never ? 52f : Math.Min(d.WeeksSinceLastDonation, 52),
            RecentCalls30d = d.RecentCallCount,

            PrevCalls = h.PrevCalls,
            PrevAccepts = h.PrevAccepts,
            PrevDeclines = h.PrevDeclines,
            PrevIgnores = h.PrevIgnores,
            // Lam tron: nguoi moi nhan 0,25 thay vi 0 hay 1
            SmoothedAcceptRate = (float)((h.PrevAccepts + 1.0) / (evaluated + 4.0)),
            LastAccepted = h.LastOutcome == 1 ? 1f : 0f,
            LastDeclined = h.LastOutcome == 2 ? 1f : 0f,
            LastIgnored = h.LastOutcome == 3 ? 1f : 0f,
            DaysSinceLastCall = h.DaysSinceLastCall is { } dc
                ? (float)Math.Min(dc, NoEventDays) : NoEventDays,
            DaysSinceLastAccept = h.DaysSinceLastAccept is { } da
                ? (float)Math.Min(da, NoEventDays) : NoEventDays
        };
    }
}