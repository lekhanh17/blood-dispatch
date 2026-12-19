using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// CANH BAO SAP THIEU MAU - SO NGAY CUNG UNG (muc 6.8)
//
// So ngay cung ung (days of supply) = kho hien co du dung bao nhieu ngay
// neu tieu thu nhu thuong le, KHONG tinh nguoi hien moi.
//
// Tieu thu cua mot ngay (theo benh vien, nhom mau, che pham) = don vi da
// den tay benh nhan:
//   - xuat tu kho (so cai kho, ly do Issued: he thong tu lay khi dieu phoi
//     hoac dieu phoi vien ghi "da phat");
//   - nguoi hien hien truc tiep cho mot yeu cau (bang Donations, theo nhom
//     va che pham cua yeu cau).
// Hai nguon khong trung nhau: mot don vi chi di mot duong.
//
// Du bao theo THU TRONG TUAN: trung binh cung thu trong 28 ngay gan nhat
// (benh vien thuong mo theo lich trong tuan nen thu Hai khac Chu nhat). Mo
// phong tung ngay toi: lo het han thi bo ra (khong dung duoc nua), con lai
// lay theo FEFO, den ngay khong du thi dung. Nho vay tieu cau (song 5 ngay)
// khong bi tinh nhu con dung duoc mai.
//
// Can it nhat 14 ngay du lieu moi du bao; it hon thi bao "chua du du lieu"
// thay vi dua mot con so khong co co so.
// =====================================================================

public static class SupplyForecaster
{
    /// <summary>Cua so tinh trung binh (4 tuan, moi thu trong tuan 4 mau).</summary>
    public const int WindowDays = 28;

    /// <summary>Du lieu ngan hon muc nay thi khong du bao.</summary>
    public const int MinHistoryDays = 14;

    /// <summary>Du bao toi da bay nhieu ngay; du hon thi bao "tren 60 ngay".</summary>
    public const int MaxForecastDays = 60;

    public enum Status
    {
        /// <summary>Chua du 14 ngay du lieu.</summary>
        NoData,

        /// <summary>Du du lieu nhung 28 ngay qua khong tieu thu.</summary>
        NoUsage,

        Ok,

        /// <summary>Duoi nguong theo doi cua che pham.</summary>
        Watch,

        /// <summary>Duoi nguong sap thieu cua che pham.</summary>
        Shortage
    }

    /// <summary>Mot lo dung duoc: so don vi, han dung (null = khong ro, coi nhu khong het han).</summary>
    public sealed record Lot(int Units, DateOnly? Expiry);

    // -----------------------------------------------------------------
    /// <summary>
    /// Trung binh tieu thu moi ngay theo thu (chi so = (int)DayOfWeek), tinh
    /// tren [windowStart, windowEnd). Moi thu chia cho so lan thu do xuat
    /// hien trong cua so - cua so ngan hon 28 ngay van dung.
    /// </summary>
    public static double[] WeekdayAverages(
        IEnumerable<(DateOnly Day, int Units)> usage, DateOnly windowStart, DateOnly windowEnd)
    {
        var totals = new double[7];
        var counts = new int[7];

        for (var d = windowStart; d < windowEnd; d = d.AddDays(1))
            counts[(int)d.DayOfWeek]++;

        foreach (var (day, units) in usage)
            if (day >= windowStart && day < windowEnd && units > 0)
                totals[(int)day.DayOfWeek] += units;

        var avg = new double[7];
        for (int i = 0; i < 7; i++)
            avg[i] = counts[i] == 0 ? 0 : totals[i] / counts[i];
        return avg;
    }

    /// <summary>
    /// So ngay kho du dung, bat dau tu hom nay (ngay 0). Ngay cuoi khong du
    /// tinh phan le (vd. 2,4). Null = khong tieu thu gi (khong the het).
    /// Toi da MaxForecastDays.
    /// </summary>
    public static double? DaysOfSupply(IReadOnlyList<Lot> lots, double[] avgByWeekday, DateOnly today)
    {
        if (avgByWeekday.All(a => a <= 0)) return null;

        // Het kho ma van co tieu thu: thieu NGAY - du hom nay khong phai thu
        // thuong dung, ca cap cuu bat ngo cung khong co gi de cap.
        if (lots.Sum(l => Math.Max(l.Units, 0)) == 0) return 0;

        // Ban sao co the tru dan, theo FEFO (khong ro han lay sau cung).
        var stock = lots
            .Where(l => l.Units > 0)
            .OrderBy(l => l.Expiry is null ? 1 : 0)
            .ThenBy(l => l.Expiry)
            .Select(l => new MutableLot(l.Units, l.Expiry))
            .ToList();

        for (int k = 0; k < MaxForecastDays; k++)
        {
            var day = today.AddDays(k);

            // Lo qua han vao ngay nay: bo, khong dung duoc nua.
            stock.RemoveAll(l => l.Expiry is { } e && e < day);

            double need = avgByWeekday[(int)day.DayOfWeek];
            if (need <= 0) continue;

            double have = stock.Sum(l => l.Units);
            if (have < need) return k + have / need;

            foreach (var lot in stock)
            {
                if (need <= 0) break;
                double take = Math.Min(lot.Units, need);
                lot.Units -= take;
                need -= take;
            }
            stock.RemoveAll(l => l.Units <= 1e-9);
        }

        return MaxForecastDays;
    }

    private sealed class MutableLot
    {
        public double Units;
        public readonly DateOnly? Expiry;
        public MutableLot(double units, DateOnly? expiry) { Units = units; Expiry = expiry; }
    }

    /// <summary>Xep loai theo nguong cua tung che pham.</summary>
    public static Status Classify(double? daysOfSupply, bool enoughHistory, BloodComponent c)
    {
        if (!enoughHistory) return Status.NoData;
        if (daysOfSupply is not { } d) return Status.NoUsage;
        if (d < ComponentInfo.ShortageDays(c)) return Status.Shortage;
        if (d < ComponentInfo.WatchDays(c)) return Status.Watch;
        return Status.Ok;
    }

    // =================================================================
    // Doc du lieu tu CSDL
    // =================================================================

    public sealed record Forecast(
        int UnitsAvailable, double AvgDailyUse, double? DaysOfSupply, Status Status);

    public sealed record HospitalForecast(
        bool EnoughHistory, int HistoryDays, int WindowDays,
        IReadOnlyDictionary<(BloodGroup Group, RhFactor Rh, BloodComponent Component), Forecast> Items);

    /// <summary>
    /// Du bao cho moi (nhom, Rh, che pham) cua mot benh vien. Chi tra cac to
    /// hop co ton kho hoac co tieu thu trong cua so.
    /// </summary>
    public static async Task<HospitalForecast> LoadAsync(
        AppDbContext db, Guid hospitalId, DateTimeOffset now, CancellationToken ct)
    {
        // Moi "ngay" deu tinh theo mui gio cua `now` - cung quy uoc voi
        // InventoryController.Today va so lieu "hom nay" o trang chu.
        var today = DateOnly.FromDateTime(now.Date);
        DateOnly DayOf(DateTimeOffset t) => DateOnly.FromDateTime(t.ToOffset(now.Offset).Date);

        // Benh vien bat dau dung he thong tu khi nao: yeu cau dau tien hoac
        // dong so cai kho dau tien.
        var firstRequest = await db.BloodRequests
            .Where(r => r.HospitalId == hospitalId)
            .MinAsync(r => (DateTimeOffset?)r.CreatedAt, ct);
        var firstMove = await db.InventoryMovements
            .Where(m => m.HospitalId == hospitalId)
            .MinAsync(m => (DateTimeOffset?)m.CreatedAt, ct);

        var start = new[] { firstRequest, firstMove }.Where(x => x is not null).Min();
        int historyDays = start is { } s ? Math.Max(0, today.DayNumber - DayOf(s).DayNumber) : 0;
        int windowDays = Math.Min(WindowDays, historyDays);
        bool enough = historyDays >= MinHistoryDays;

        var windowStart = today.AddDays(-windowDays);
        var since = new DateTimeOffset(windowStart.ToDateTime(TimeOnly.MinValue), now.Offset);
        var until = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), now.Offset);

        // --- Tieu thu: xuat kho + hien truc tiep cho yeu cau ---
        var issued = await db.InventoryMovements
            .Where(m => m.HospitalId == hospitalId && m.Reason == InventoryMovementReason.Issued
                     && m.CreatedAt >= since && m.CreatedAt < until)
            .Select(m => new { m.BloodGroup, m.RhFactor, m.Component, m.CreatedAt, Units = -m.Delta })
            .ToListAsync(ct);

        var donated = await db.Donations
            .Where(d => d.HospitalId == hospitalId && d.BloodRequestId != null
                     && d.DonatedAt >= since && d.DonatedAt < until)
            .Select(d => new
            {
                d.BloodRequest!.BloodGroup,
                d.BloodRequest.RhFactor,
                d.BloodRequest.Component,
                CreatedAt = d.DonatedAt,
                Units = 1
            })
            .ToListAsync(ct);

        var usage = issued.Concat(donated)
            .GroupBy(u => (u.BloodGroup, u.RhFactor, u.Component))
            .ToDictionary(
                g => g.Key,
                g => g.Select(u => (DayOf(u.CreatedAt), u.Units)).ToList());

        // --- Ton kho dung duoc theo lo ---
        var lots = await db.BloodInventories
            .Where(i => i.HospitalId == hospitalId)
            .Usable(today)
            .Select(i => new { i.BloodGroup, i.RhFactor, i.Component, i.UnitsAvailable, i.ExpiryDate })
            .ToListAsync(ct);

        var lotsByKey = lots
            .GroupBy(l => (l.BloodGroup, l.RhFactor, l.Component))
            .ToDictionary(g => g.Key, g => g.Select(l => new Lot(l.UnitsAvailable, l.ExpiryDate)).ToList());

        var keys = lotsByKey.Keys.Union(usage.Keys);
        var items = new Dictionary<(BloodGroup, RhFactor, BloodComponent), Forecast>();

        foreach (var key in keys)
        {
            var keyLots = lotsByKey.GetValueOrDefault(key) ?? new List<Lot>();
            int units = keyLots.Sum(l => l.Units);

            if (!enough)
            {
                items[key] = new Forecast(units, 0, null, Status.NoData);
                continue;
            }

            var avg = WeekdayAverages(usage.GetValueOrDefault(key) ?? new(), windowStart, today);
            double avgDaily = avg.Average();
            var dos = DaysOfSupply(keyLots, avg, today);
            items[key] = new Forecast(units, Math.Round(avgDaily, 2),
                dos is { } d ? Math.Round(d, 1) : null, Classify(dos, true, key.Component));
        }

        return new HospitalForecast(enough, historyDays, windowDays, items);
    }
}
