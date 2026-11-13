using System.Globalization;
using System.Text;

namespace BloodDispatch.Simulation.Engine;

// =====================================================================
// DU LIEU HUAN LUYEN MO HINH DU DOAN XAC SUAT PHAN HOI
//
// Moi lan bo mo phong gui mot loi goi VA tung dong xu xem nguoi do co
// dong y khong, ghi lai mot dong: dac trung + nhan (dong y = 1).
//
// NGUYEN TAC CHONG "NHIN TROM":
//   - Moi dac trung duoc chup TRUOC khi loi goi duoc tinh vao lich su
//     (truoc CallTimes.Add, truoc OnCallSent). Tuc la chi dung thong tin
//     co san tai thoi diem goi, dung nhu he thong that.
//   - Trait va Engagement KHONG BAO GIO la dac trung. TrueProbability
//     duoc ghi kem chi de do sai so toi thieu co the dat duoc (moc "toan
//     tri"), tuyet doi khong dua vao huan luyen.
// =====================================================================

public sealed class CallRecord
{
    // ---- Dinh danh, khong phai dac trung ----
    public string Strategy { get; init; } = string.Empty;
    public int Seed { get; init; }
    public int RequestId { get; init; }
    public Guid DonorId { get; init; }
    public DateTimeOffset CallTime { get; init; }

    // ---- Nhan ----
    public bool Accepted { get; set; }

    // ---- Dac trung cua lan goi ----
    public double DistanceMeters { get; init; }
    public int TravelMinutes { get; init; }
    public int HourOfDay { get; init; }
    public int Month { get; init; }
    public int Priority { get; init; }

    /// <summary>So don vi con thieu tai luc goi.</summary>
    public int UnitsRemaining { get; init; }

    /// <summary>Dot goi thu may cua yeu cau nay (1..4).</summary>
    public int RoundNumber { get; init; }

    /// <summary>Nhom mau benh nhan va nguoi hien (gia tri enum dang so).</summary>
    public int RequestGroup { get; init; }
    public int RequestRh { get; init; }
    public int DonorGroup { get; init; }
    public int DonorRh { get; init; }

    // ---- Dac trung cua nguoi hien ----
    public int Age { get; init; }
    public decimal WeightKg { get; init; }

    /// <summary>-1 neu chua hien lan nao.</summary>
    public int WeeksSinceLastDonation { get; init; }
    public int RecentCalls30d { get; init; }

    // ---- Lich su tuong tac (quan sat duoc) ----
    public int PrevCalls { get; init; }
    public int PrevAccepts { get; init; }
    public int PrevDeclines { get; init; }
    public int PrevIgnores { get; init; }

    /// <summary>
    /// Ti le dong y co lam tron: (dong y + 1) / (so lan co ket qua + 4).
    /// Nguoi moi chua co lich su nhan 0,25 - xap xi muc trung binh -
    /// thay vi 0 hay 1, tranh mo hinh tin qua muc vao mot hai lan dau.
    /// </summary>
    public double SmoothedAcceptRate { get; init; }

    /// <summary>0 chua co, 1 dong y, 2 tu choi, 3 im lang.</summary>
    public int LastOutcome { get; init; }

    /// <summary>-1 neu chua tung duoc goi.</summary>
    public double DaysSinceLastCall { get; init; }

    /// <summary>-1 neu chua tung dong y.</summary>
    public double DaysSinceLastAccept { get; init; }

    // ---- CHI DE DANH GIA, KHONG DUA VAO HUAN LUYEN ----
    public double TrueProbability { get; set; }

    /// <summary>
    /// Chup dac trung TRUOC khi loi goi hien tai duoc ghi vao lich su.
    /// </summary>
    public static CallRecord Capture(
        string strategy, int seed, SimRequest req, SimDonor d,
        DateTimeOffset now, int travelMinutes, int unitsRemaining, int round)
    {
        var today = DateOnly.FromDateTime(now.Date);
        int weeks = d.WeeksSinceLastDonation(today);
        int evaluated = d.Accepts + d.Declines + d.Ignores;

        return new CallRecord
        {
            Strategy = strategy,
            Seed = seed,
            RequestId = req.Id,
            DonorId = d.Id,
            CallTime = now,

            DistanceMeters = d.DistanceMeters[req.HospitalIndex],
            TravelMinutes = travelMinutes,
            HourOfDay = now.Hour,
            Month = now.Month,
            Priority = (int)req.Priority,
            UnitsRemaining = unitsRemaining,
            RoundNumber = round,
            RequestGroup = (int)req.Group,
            RequestRh = (int)req.Rh,
            DonorGroup = (int)d.Group,
            DonorRh = (int)d.Rh,

            Age = d.Age,
            WeightKg = d.WeightKg,
            WeeksSinceLastDonation = weeks == int.MaxValue ? -1 : weeks,
            RecentCalls30d = d.RecentCallCount(now),

            PrevCalls = d.CallsReceived,
            PrevAccepts = d.Accepts,
            PrevDeclines = d.Declines,
            PrevIgnores = d.Ignores,
            SmoothedAcceptRate = (d.Accepts + 1.0) / (evaluated + 4.0),
            LastOutcome = d.LastOutcome,
            DaysSinceLastCall = d.LastCallAt is { } lc ? (now - lc).TotalDays : -1,
            DaysSinceLastAccept = d.LastAcceptAt is { } la ? (now - la).TotalDays : -1
        };
    }
}

/// <summary>Ghi CallRecord ra file CSV (dau cham thap phan, UTF-8).</summary>
public sealed class TrainingDataWriter : IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly StreamWriter _w;

    public int Rows { get; private set; }

    public TrainingDataWriter(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _w = new StreamWriter(path, append: false, new UTF8Encoding(false));
        _w.WriteLine(string.Join(',',
            "Strategy", "Seed", "RequestId", "DonorId", "CallTime", "Accepted",
            "DistanceMeters", "TravelMinutes", "HourOfDay", "Month", "Priority",
            "UnitsRemaining", "RoundNumber",
            "RequestGroup", "RequestRh", "DonorGroup", "DonorRh",
            "Age", "WeightKg", "WeeksSinceLastDonation", "RecentCalls30d",
            "PrevCalls", "PrevAccepts", "PrevDeclines", "PrevIgnores",
            "SmoothedAcceptRate", "LastOutcome", "DaysSinceLastCall", "DaysSinceLastAccept",
            "TrueProbability"));
    }

    public void Write(CallRecord r)
    {
        _w.WriteLine(string.Join(',',
            r.Strategy, r.Seed.ToString(Inv), r.RequestId.ToString(Inv), r.DonorId,
            r.CallTime.ToString("o", Inv), r.Accepted ? "1" : "0",
            r.DistanceMeters.ToString("0.#", Inv),
            r.TravelMinutes.ToString(Inv), r.HourOfDay.ToString(Inv), r.Month.ToString(Inv),
            r.Priority.ToString(Inv), r.UnitsRemaining.ToString(Inv), r.RoundNumber.ToString(Inv),
            r.RequestGroup.ToString(Inv), r.RequestRh.ToString(Inv),
            r.DonorGroup.ToString(Inv), r.DonorRh.ToString(Inv),
            r.Age.ToString(Inv), r.WeightKg.ToString("0.##", Inv),
            r.WeeksSinceLastDonation.ToString(Inv), r.RecentCalls30d.ToString(Inv),
            r.PrevCalls.ToString(Inv), r.PrevAccepts.ToString(Inv),
            r.PrevDeclines.ToString(Inv), r.PrevIgnores.ToString(Inv),
            r.SmoothedAcceptRate.ToString("0.#####", Inv), r.LastOutcome.ToString(Inv),
            r.DaysSinceLastCall.ToString("0.###", Inv), r.DaysSinceLastAccept.ToString("0.###", Inv),
            r.TrueProbability.ToString("0.#####", Inv)));
        Rows++;
    }

    public void Dispose() => _w.Dispose();
}