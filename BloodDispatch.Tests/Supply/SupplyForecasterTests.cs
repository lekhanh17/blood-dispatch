using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.TestSupport;
using static BloodDispatch.Api.Services.SupplyForecaster;

namespace BloodDispatch.Tests.Supply;

// =====================================================================
// Muc 6.8 - so ngay cung ung: ham tinh thuan (khong CSDL) va doc du lieu.
// =====================================================================

public class SupplyForecasterTests
{
    // Thu Bay 19/12/2026 - co dinh de kiem tra theo thu trong tuan.
    private static readonly DateOnly Sat = new(2026, 12, 19);

    private static double[] Flat(double perDay) => Enumerable.Repeat(perDay, 7).ToArray();

    [Fact]
    public void Trung_binh_theo_thu_chia_dung_so_lan_xuat_hien()
    {
        var start = Sat.AddDays(-28);
        // Moi thu Hai trong 4 tuan dung 4 don vi; them 1 dong ngoai cua so.
        var usage = Enumerable.Range(0, 28)
            .Select(i => start.AddDays(i))
            .Where(d => d.DayOfWeek == DayOfWeek.Monday)
            .Select(d => (d, 4))
            .Append((Sat, 100))                 // hom nay: ngoai cua so [start, Sat)
            .Append((start.AddDays(-1), 100))   // truoc cua so
            .ToList();

        var avg = WeekdayAverages(usage, start, Sat);

        Assert.Equal(4, avg[(int)DayOfWeek.Monday]);
        Assert.All(Enumerable.Range(0, 7).Where(i => i != (int)DayOfWeek.Monday), i => Assert.Equal(0, avg[i]));
    }

    [Fact]
    public void Cua_so_ngan_van_chia_dung_so_lan_cua_tung_thu()
    {
        // 10 ngay: Thu Bay..Thu Hai tuan sau -> co 2 Thu Bay, 2 Chu nhat, 2 Thu Hai
        var start = Sat.AddDays(-10);   // Thu Tu 9/12
        var usage = new List<(DateOnly, int)> { (start, 6), (start.AddDays(7), 2) };   // hai Thu Tu

        var avg = WeekdayAverages(usage, start, Sat);

        Assert.Equal(4, avg[(int)DayOfWeek.Wednesday]);   // (6 + 2) / 2
    }

    [Fact]
    public void Khong_tieu_thu_thi_khong_the_het()
    {
        Assert.Null(DaysOfSupply(new[] { new Lot(5, null) }, Flat(0), Sat));
    }

    [Theory]
    [InlineData(10, 2.0, 5.0)]
    [InlineData(5, 2.0, 2.5)]     // ngay thu 3 chi du mot nua
    [InlineData(0, 2.0, 0.0)]     // het san
    public void Kho_chia_tieu_thu_deu(int units, double perDay, double expected)
    {
        Assert.Equal(expected, DaysOfSupply(new[] { new Lot(units, null) }, Flat(perDay), Sat)!.Value, 6);
    }

    [Fact]
    public void Het_kho_thi_0_ngay_du_hom_nay_khong_phai_thu_dung()
    {
        var avg = new double[7];
        avg[(int)DayOfWeek.Monday] = 3;   // hom nay Thu Bay
        Assert.Equal(0.0, DaysOfSupply(Array.Empty<Lot>(), avg, Sat));
        Assert.Equal(0.0, DaysOfSupply(new[] { new Lot(0, null) }, avg, Sat));
    }

    [Fact]
    public void Kho_rat_lon_thi_dung_o_60_ngay()
    {
        // 70 don vi, dung 1/ngay: thuc te du 70 ngay nhung chi du bao toi 60.
        Assert.Equal(MaxForecastDays, DaysOfSupply(new[] { new Lot(70, null) }, Flat(1), Sat));
        Assert.Equal(MaxForecastDays, DaysOfSupply(new[] { new Lot(100_000, null) }, Flat(1), Sat));
    }

    [Fact]
    public void Tinh_theo_thu_trong_tuan()
    {
        var avg = new double[7];
        avg[(int)DayOfWeek.Monday] = 10;   // chi dung thu Hai

        // Hom nay Thu Bay: Thu Bay, Chu nhat khong dung; Thu Hai can 10, co 5.
        Assert.Equal(2.5, DaysOfSupply(new[] { new Lot(5, null) }, avg, Sat)!.Value, 6);
    }

    [Fact]
    public void Lo_het_han_bi_bo_khong_tinh_la_con_dung()
    {
        // Tieu cau: 10 don vi, het han ngay mai; dung 1/ngay.
        // Ngay 0, ngay 1 dung duoc; ngay 2 lo da qua han -> het.
        var lots = new[] { new Lot(10, Sat.AddDays(1)) };
        Assert.Equal(2.0, DaysOfSupply(lots, Flat(1), Sat)!.Value, 6);
    }

    [Fact]
    public void Mo_phong_lay_lo_het_han_som_truoc()
    {
        // 2 don vi het han ngay mai + 5 don vi khong ro han; dung 1/ngay.
        // FEFO: dung het 2 don vi sap het han truoc -> 7 ngay.
        // (Neu lay lo khong ro han truoc, 2 don vi kia bi bo -> chi 5 ngay.)
        var lots = new[] { new Lot(5, null), new Lot(2, Sat.AddDays(1)) };
        Assert.Equal(7.0, DaysOfSupply(lots, Flat(1), Sat)!.Value, 6);
    }

    [Theory]
    [InlineData(BloodComponent.RedCells, 6.9, Status.Shortage)]
    [InlineData(BloodComponent.RedCells, 7.0, Status.Watch)]
    [InlineData(BloodComponent.RedCells, 13.9, Status.Watch)]
    [InlineData(BloodComponent.RedCells, 14.0, Status.Ok)]
    [InlineData(BloodComponent.WholeBlood, 6.0, Status.Shortage)]
    [InlineData(BloodComponent.Platelets, 1.9, Status.Shortage)]
    [InlineData(BloodComponent.Platelets, 2.5, Status.Watch)]
    [InlineData(BloodComponent.Platelets, 3.0, Status.Ok)]
    [InlineData(BloodComponent.Plasma, 13.0, Status.Shortage)]
    [InlineData(BloodComponent.Plasma, 29.0, Status.Watch)]
    [InlineData(BloodComponent.Plasma, 30.0, Status.Ok)]
    public void Nguong_theo_che_pham(BloodComponent c, double dos, Status expected)
    {
        Assert.Equal(expected, Classify(dos, true, c));
    }

    [Fact]
    public void Chua_du_du_lieu_va_khong_tieu_thu()
    {
        Assert.Equal(Status.NoData, Classify(1.0, false, BloodComponent.RedCells));
        Assert.Equal(Status.NoUsage, Classify(null, true, BloodComponent.RedCells));
    }

    // ---------------------------------------------------------------
    // Doc tu CSDL
    // ---------------------------------------------------------------

    private static InventoryMovement Issued(Hospital h, int units, DateTimeOffset at,
        BloodComponent c = BloodComponent.RedCells, InventoryMovementReason reason = InventoryMovementReason.Issued) => new()
    {
        Id = Guid.NewGuid(),
        HospitalId = h.Id,
        BloodGroup = BloodGroup.O,
        RhFactor = RhFactor.Positive,
        Component = c,
        Delta = -units,
        Reason = reason,
        CreatedAt = at
    };

    /// <summary>Benh vien bat dau dung he thong tu [days] ngay truoc.</summary>
    private static void StartedDaysAgo(Infrastructure.Data.AppDbContext db, Hospital h, int days)
    {
        var r = TestDb.AddRequest(db, h);
        r.CreatedAt = DateTimeOffset.Now.AddDays(-days);
        r.Status = RequestStatus.Fulfilled;
    }

    [Fact]
    public async Task Chua_du_14_ngay_thi_khong_du_bao()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        StartedDaysAgo(db, h, 10);
        TestDb.AddLot(db, h, 3, BloodComponent.RedCells, TestDb.Day(20));
        db.InventoryMovements.Add(Issued(h, 5, DateTimeOffset.Now.AddDays(-2)));
        await db.SaveChangesAsync();

        var f = await LoadAsync(db, h.Id, DateTimeOffset.Now, default);

        Assert.False(f.EnoughHistory);
        Assert.Equal(10, f.HistoryDays);
        var item = f.Items[(BloodGroup.O, RhFactor.Positive, BloodComponent.RedCells)];
        Assert.Equal(Status.NoData, item.Status);
        Assert.Null(item.DaysOfSupply);
        Assert.Equal(3, item.UnitsAvailable);
    }

    [Fact]
    public async Task Tieu_thu_gom_xuat_kho_va_hien_truc_tiep_trong_cua_so()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "Benh vien khac");
        StartedDaysAgo(db, h, 60);
        var now = DateTimeOffset.Now;

        // Trong cua so 28 ngay: 28 don vi xuat kho + 28 lan hien truc tiep
        // = 56 / 28 ngay = 2 don vi moi ngay.
        for (int i = 1; i <= 28; i++)
            db.InventoryMovements.Add(Issued(h, 1, now.AddDays(-i)));

        var req = TestDb.AddRequest(db, h);
        req.Component = BloodComponent.RedCells;
        var donor = TestDb.AddDonor(db);
        for (int i = 1; i <= 28; i++)
            db.Donations.Add(new Donation
            {
                Id = Guid.NewGuid(), DonorId = donor.Id, HospitalId = h.Id,
                BloodRequestId = req.Id, DonatedAt = now.AddDays(-i), VolumeMl = 350
            });

        // Khong duoc tinh: ngoai cua so, ly do khac, benh vien khac, hien khong cho yeu cau
        db.InventoryMovements.Add(Issued(h, 50, now.AddDays(-40)));
        db.InventoryMovements.Add(Issued(h, 50, now.AddDays(-3), reason: InventoryMovementReason.Expired));
        db.InventoryMovements.Add(Issued(other, 50, now.AddDays(-3)));
        db.Donations.Add(new Donation { Id = Guid.NewGuid(), DonorId = donor.Id, HospitalId = h.Id, DonatedAt = now.AddDays(-2), VolumeMl = 350 });

        TestDb.AddLot(db, h, 9, BloodComponent.RedCells, null);
        await db.SaveChangesAsync();

        var f = await LoadAsync(db, h.Id, now, default);

        Assert.True(f.EnoughHistory);
        Assert.Equal(28, f.WindowDays);
        var item = f.Items[(BloodGroup.O, RhFactor.Positive, BloodComponent.RedCells)];
        Assert.Equal(2.0, item.AvgDailyUse, 6);
        Assert.Equal(4.5, item.DaysOfSupply);        // 9 don vi / 2 moi ngay
        Assert.Equal(Status.Shortage, item.Status);  // < 7 ngay voi hong cau
    }

    [Fact]
    public async Task Ngay_tinh_theo_mui_gio_cua_now_khong_theo_may_chu()
    {
        // 20:00 ngay 20/12 o mui gio -05:00 = 08:00 ngay 21/12 o Viet Nam.
        // Moi moc ngay phai theo mui gio cua `now` (cung quy uoc voi man kho),
        // khong theo mui gio may chay.
        var now = new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.FromHours(-5));
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        r.CreatedAt = now.AddDays(-40);
        r.Status = RequestStatus.Fulfilled;

        // Lo het han dung hom nay (20/12) van con dung duoc.
        TestDb.AddLot(db, h, 10, BloodComponent.RedCells, new DateOnly(2026, 12, 20));
        // Ngay dau cua so (22/11), 20:00 theo mui gio cua now - o Viet Nam da
        // la sang 23/11, nen gom theo gio may se roi vao thu Hai.
        db.InventoryMovements.Add(Issued(h, 28, new DateTimeOffset(2026, 11, 22, 20, 0, 0, TimeSpan.FromHours(-5))));
        await db.SaveChangesAsync();

        var f = await LoadAsync(db, h.Id, now, default);

        Assert.Equal(40, f.HistoryDays);
        var item = f.Items[(BloodGroup.O, RhFactor.Positive, BloodComponent.RedCells)];
        Assert.Equal(10, item.UnitsAvailable);
        Assert.Equal(1.0, item.AvgDailyUse, 6);
        // 22/11 va 20/12 deu la Chu nhat: Chu nhat dung 28/4 = 7, ngay khac 0.
        // Hom nay dung 7 trong 10; mai lo het han nen Chu nhat toi (sau 7
        // ngay) khong con gi -> du 7 ngay. Neu "hom nay" lech sang 21/12 thi
        // lo da qua han, ton = 0.
        Assert.Equal(7.0, item.DaysOfSupply);
        Assert.Equal(Status.Watch, item.Status);
    }

    [Fact]
    public async Task Co_tieu_thu_ma_het_kho_thi_0_ngay()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        StartedDaysAgo(db, h, 30);
        db.InventoryMovements.Add(Issued(h, 4, DateTimeOffset.Now.AddDays(-5), BloodComponent.Platelets));
        await db.SaveChangesAsync();

        var f = await LoadAsync(db, h.Id, DateTimeOffset.Now, default);

        var item = f.Items[(BloodGroup.O, RhFactor.Positive, BloodComponent.Platelets)];
        Assert.Equal(0, item.UnitsAvailable);
        Assert.Equal(0.0, item.DaysOfSupply);
        Assert.Equal(Status.Shortage, item.Status);
    }

    [Fact]
    public async Task Co_kho_khong_tieu_thu_thi_bao_khong_tieu_thu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        StartedDaysAgo(db, h, 30);
        TestDb.AddLot(db, h, 8, BloodComponent.Plasma, TestDb.Day(200));
        TestDb.AddLot(db, h, 8, BloodComponent.Plasma, TestDb.Day(-1));   // qua han: khong tinh ton
        await db.SaveChangesAsync();

        var f = await LoadAsync(db, h.Id, DateTimeOffset.Now, default);

        var item = f.Items[(BloodGroup.O, RhFactor.Positive, BloodComponent.Plasma)];
        Assert.Equal(8, item.UnitsAvailable);
        Assert.Null(item.DaysOfSupply);
        Assert.Equal(Status.NoUsage, item.Status);
    }
}
