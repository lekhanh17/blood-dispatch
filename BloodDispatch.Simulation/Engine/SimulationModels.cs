using BloodDispatch.Domain.Enums;

namespace BloodDispatch.Simulation.Engine;

// =====================================================================
// Cac kieu du lieu cua bo mo phong.
// Toan bo mo phong chay TRONG BO NHO - co so du lieu chi dung mot lan
// de nap quan the nguoi hien va danh sach benh vien.
// =====================================================================

/// <summary>Mot benh vien trong mo phong.</summary>
public sealed class SimHospital
{
    public required int Index { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; init; }
}

/// <summary>
/// Mot nguoi hien trong mo phong. Trang thai thay doi theo thoi gian:
/// ngay hien gan nhat, lich su loi goi, muc gan bo, va co con hoat dong hay khong.
/// </summary>
public sealed class SimDonor
{
    public required Guid Id { get; init; }
    public required BloodGroup Group { get; init; }
    public required RhFactor Rh { get; init; }
    public required int Age { get; init; }
    public required decimal WeightKg { get; init; }
    public Gender Gender { get; init; } = Gender.Other;
    public required bool HealthEligible { get; init; }

    /// <summary>Khoang cach toi tung benh vien, tinh san mot lan khi nap du lieu.</summary>
    public required double[] DistanceMeters { get; init; }

    /// <summary>
    /// He so phan hoi rieng cua tung ca nhan, co dinh suot mo phong.
    /// Day la yeu to AN mà thuat toan khong biet - no tao ra su khac biet
    /// giua xac suat THAT va xac suat DU DOAN.
    /// </summary>
    public required double Trait { get; init; }

    public DateOnly? LastDonation { get; set; }
    public List<DateTimeOffset> CallTimes { get; } = new();

    /// <summary>Muc gan bo voi he thong, giam dan khi bi goi nhieu ma khong hop ly.</summary>
    public double Engagement { get; set; } = 1.0;

    /// <summary>Con nhan loi goi hay da bo cuoc.</summary>
    public bool Active { get; set; } = true;

    // -----------------------------------------------------------------
    // LICH SU TUONG TAC QUAN SAT DUOC
    //
    // Khac voi Trait va Engagement (an, chi the gioi mo phong biet), cac
    // dai luong duoi day he thong that CUNG GHI LAI DUOC: moi loi goi trong
    // bang Calls deu co trang thai Accepted / Declined / Expired. Mo hinh
    // hoc may chi duoc phep dung nhom nay de du doan.
    // -----------------------------------------------------------------

    /// <summary>Tong so loi goi da nhan (ke ca loi goi gui sau khi yeu cau da du).</summary>
    public int CallsReceived { get; set; }

    /// <summary>So lan dong y.</summary>
    public int Accepts { get; set; }

    /// <summary>So lan tu choi ro rang.</summary>
    public int Declines { get; set; }

    /// <summary>So lan im lang den het han.</summary>
    public int Ignores { get; set; }

    /// <summary>Ket qua lan gan nhat: 0 chua co, 1 dong y, 2 tu choi, 3 im lang.</summary>
    public int LastOutcome { get; set; }

    public DateTimeOffset? LastCallAt { get; set; }
    public DateTimeOffset? LastAcceptAt { get; set; }

    public int TravelMinutesTo(int hospitalIndex, double speedKmh)
        => (int)Math.Ceiling(DistanceMeters[hospitalIndex] / 1000.0 / speedKmh * 60);

    public int WeeksSinceLastDonation(DateOnly today)
        => LastDonation is { } last ? (today.DayNumber - last.DayNumber) / 7 : int.MaxValue;

    public int RecentCallCount(DateTimeOffset now)
    {
        var since = now.AddDays(-30);
        int n = 0;
        for (int i = CallTimes.Count - 1; i >= 0; i--)
        {
            if (CallTimes[i] < since) break;
            n++;
        }
        return n;
    }

    public void Reset()
    {
        CallTimes.Clear();
        Engagement = 1.0;
        Active = true;
        LastDonation = InitialLastDonation;

        CallsReceived = 0;
        Accepts = 0;
        Declines = 0;
        Ignores = 0;
        LastOutcome = 0;
        LastCallAt = null;
        LastAcceptAt = null;
    }

    public DateOnly? InitialLastDonation { get; set; }
}

/// <summary>Mot yeu cau mau sinh ra trong mo phong.</summary>
public sealed class SimRequest
{
    public required int Id { get; init; }
    public required int HospitalIndex { get; init; }
    public required BloodGroup Group { get; init; }
    public required RhFactor Rh { get; init; }
    public required int UnitsNeeded { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset Deadline { get; init; }
    public required RequestPriority Priority { get; init; }

    public bool IsRare => Rh == RhFactor.Negative;
}

/// <summary>Ket qua xu ly mot yeu cau.</summary>
public sealed class RequestOutcome
{
    public required int RequestId { get; init; }
    public required bool Fulfilled { get; init; }
    public required int UnitsNeeded { get; init; }
    public required int UnitsCollected { get; init; }
    public required int CallsSent { get; init; }
    public required int Rounds { get; init; }
    public required double MinutesToResolve { get; init; }
    public required bool IsRare { get; init; }
    /// <summary>So don vi nhom O dung cho benh nhan KHONG phai nhom O.</summary>
    public required int ONegativeSpent { get; init; }
    public required int OUnitsForNonOPatient { get; init; }
}

/// <summary>Tham so cau hinh mo phong.</summary>
public sealed class SimConfig
{
    public int Months { get; init; } = 12;
    public double RequestsPerDay { get; init; } = 3.0;

    /// <summary>Ti le benh nhan Rh am trong dong yeu cau.
    /// Co y nang len 1% (thay vi 0,1% dan so) de co du mau do chi so nhom hiem.
    /// Day la lay mau phan tang, can ghi ro trong bao cao.</summary>
    public double RarePatientRate { get; init; } = 0.01;

    public double UrbanSpeedKmh { get; init; } = 22.0;

    /// <summary>Thoi gian cho phan hoi moi dot, tinh bang phut.</summary>
    public int RoundWaitMinutes { get; init; } = 45;
    public int MaxRounds { get; init; } = 4;

    /// <summary>Nguong muc gan bo, duoi muc nay nguoi hien bo cuoc.</summary>
    public double ChurnThreshold { get; init; } = 0.35;

    public int Seed { get; init; } = 20261020;
}

/// <summary>Chi so danh gia cua mot chien luoc trong mot lan chay.</summary>
public sealed class StrategyMetrics
{
    public required string Strategy { get; init; }
    public required int Seed { get; init; }

    public int TotalRequests { get; set; }
    public int FulfilledRequests { get; set; }

    public int RareRequests { get; set; }
    public int RareFulfilled { get; set; }

    public int TotalCalls { get; set; }
    public int TotalUnitsCollected { get; set; }

    public int OUnitsForNonOPatient { get; set; }

    public int DonorsTotal { get; set; }
    public int DonorsChurned { get; set; }

    public List<double> ResolveMinutes { get; } = new();

    public double FulfillmentRate => TotalRequests == 0 ? 0 : 100.0 * FulfilledRequests / TotalRequests;
    public double RareFulfillmentRate => RareRequests == 0 ? 0 : 100.0 * RareFulfilled / RareRequests;
    public double CallsPerUnit => TotalUnitsCollected == 0 ? 0 : (double)TotalCalls / TotalUnitsCollected;
    public double ChurnRate => DonorsTotal == 0 ? 0 : 100.0 * DonorsChurned / DonorsTotal;

    public double MedianResolveMinutes
    {
        get
        {
            if (ResolveMinutes.Count == 0) return 0;
            var s = ResolveMinutes.OrderBy(x => x).ToList();
            int m = s.Count / 2;
            return s.Count % 2 == 1 ? s[m] : (s[m - 1] + s[m]) / 2.0;
        }
    }
}