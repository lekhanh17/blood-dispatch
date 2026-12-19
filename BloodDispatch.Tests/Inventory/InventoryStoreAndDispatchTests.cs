using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BloodDispatch.Tests.Inventory;

// =====================================================================
// Muc 6.4 - lay mau tu kho theo lo (FEFO, bo lo qua han, dung che pham)
// va dieu phoi dung che pham.
// =====================================================================

public class InventoryStoreAndDispatchTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Now;
    private static DateOnly Today => TestDb.Day(0);

    [Fact]
    public async Task Lay_theo_FEFO_bo_lo_qua_han_lo_khong_ro_han_lay_sau_cung()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var legacy = TestDb.AddLot(db, h, 5, expiry: null);
        var later = TestDb.AddLot(db, h, 2, expiry: TestDb.Day(20));
        var soon = TestDb.AddLot(db, h, 2, expiry: TestDb.Day(3));
        var today = TestDb.AddLot(db, h, 1, expiry: TestDb.Day(0));     // con dung het hom nay
        var expired = TestDb.AddLot(db, h, 9, expiry: TestDb.Day(-1));
        await db.SaveChangesAsync();
        var reqId = Guid.NewGuid();

        int taken = await InventoryStore.TakeAsync(db, h.Id, BloodGroup.O, RhFactor.Positive,
            BloodComponent.WholeBlood, 6, Today, Now, reqId, null, default);
        await db.SaveChangesAsync();

        Assert.Equal(6, taken);
        Assert.Equal(0, today.UnitsAvailable);
        Assert.Equal(0, soon.UnitsAvailable);
        Assert.Equal(0, later.UnitsAvailable);
        Assert.Equal(4, legacy.UnitsAvailable);       // lay 1, lay sau cung
        Assert.Equal(9, expired.UnitsAvailable);      // khong dung lo qua han

        var moves = await db.InventoryMovements.AsNoTracking().ToListAsync();
        Assert.Equal(4, moves.Count);
        Assert.All(moves, m =>
        {
            Assert.Equal(InventoryMovementReason.Issued, m.Reason);
            Assert.Equal(reqId, m.BloodRequestId);
            Assert.True(m.Delta < 0);
        });
        Assert.Equal(-6, moves.Sum(m => m.Delta));
    }

    [Fact]
    public async Task Chi_lay_dung_che_pham_va_dung_nhom()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var plasma = TestDb.AddLot(db, h, 3, BloodComponent.Plasma, TestDb.Day(100));
        var platelets = TestDb.AddLot(db, h, 3, BloodComponent.Platelets, TestDb.Day(2));
        var otherGroup = TestDb.AddLot(db, h, 3, BloodComponent.Plasma, TestDb.Day(100), BloodGroup.A);
        await db.SaveChangesAsync();

        int taken = await InventoryStore.TakeAsync(db, h.Id, BloodGroup.O, RhFactor.Positive,
            BloodComponent.Plasma, 10, Today, Now, null, null, default);

        Assert.Equal(3, taken);
        Assert.Equal(0, plasma.UnitsAvailable);
        Assert.Equal(3, platelets.UnitsAvailable);
        Assert.Equal(3, otherGroup.UnitsAvailable);
    }

    [Fact]
    public async Task Khong_can_thi_khong_lay_va_khong_ghi_so_cai()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        TestDb.AddLot(db, h, 3, expiry: TestDb.Day(5));
        await db.SaveChangesAsync();

        Assert.Equal(0, await InventoryStore.TakeAsync(db, h.Id, BloodGroup.O, RhFactor.Positive,
            BloodComponent.WholeBlood, 0, Today, Now, null, null, default));
        Assert.Empty(db.InventoryMovements.Local);
    }

    [Fact]
    public async Task Ton_hong_cau_chi_tinh_toan_phan_va_hong_cau_con_han()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        TestDb.AddLot(db, h, 4, BloodComponent.WholeBlood, null);
        TestDb.AddLot(db, h, 3, BloodComponent.RedCells, TestDb.Day(10));
        TestDb.AddLot(db, h, 7, BloodComponent.RedCells, TestDb.Day(-2));    // qua han
        TestDb.AddLot(db, h, 9, BloodComponent.Platelets, TestDb.Day(2));    // khong co hong cau
        TestDb.AddLot(db, h, 0, BloodComponent.WholeBlood, TestDb.Day(5), BloodGroup.A);
        await db.SaveChangesAsync();

        var stock = await InventoryStore.RedCellStockAsync(db, new[] { h.Id }, Today, default);

        Assert.Equal(7, stock[(h.Id, BloodGroup.O, RhFactor.Positive)].Units);
        var a = stock[(h.Id, BloodGroup.A, RhFactor.Positive)];
        Assert.True(a.HasData);
        Assert.Equal(0, a.Units);
        Assert.False(stock.ContainsKey((h.Id, BloodGroup.B, RhFactor.Positive)));
    }

    // ---------------------------------------------------------------
    // Qua DispatchService
    // ---------------------------------------------------------------

    [Fact]
    public async Task Dieu_phoi_lay_kho_dung_che_pham_bo_qua_han()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var wrongComponent = TestDb.AddLot(db, h, 5, BloodComponent.WholeBlood, TestDb.Day(10));
        var expired = TestDb.AddLot(db, h, 5, BloodComponent.Plasma, TestDb.Day(-1));
        var good = TestDb.AddLot(db, h, 2, BloodComponent.Plasma, TestDb.Day(60));
        // Can 3, kho dung duoc chi co 2: yeu cau chua du nen van mo. (Neu du,
        // DispatchService dong cac loi goi khac bang ExecuteUpdate - CSDL bo
        // nho khong chay duoc lenh do; nhanh do da co test rieng o 6.1.)
        var r = TestDb.AddRequest(db, h, unitsNeeded: 3);
        r.Component = BloodComponent.Plasma;
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.Equal(0, good.UnitsAvailable);
        Assert.Equal(5, expired.UnitsAvailable);
        Assert.Equal(5, wrongComponent.UnitsAvailable);
        Assert.Contains("Da lay 2 don vi tu kho", res.Message);

        var saved = await db.BloodRequests.AsNoTracking().SingleAsync();
        Assert.Equal(2, saved.UnitsFulfilled);
        Assert.Equal(RequestStatus.Open, saved.Status);

        var move = await db.InventoryMovements.AsNoTracking().SingleAsync();
        Assert.Equal(-2, move.Delta);
        Assert.Equal(r.Id, move.BloodRequestId);
        Assert.Equal(BloodComponent.Plasma, move.Component);
    }

    [Fact]
    public async Task Yeu_cau_huyet_tuong_goi_nguoi_theo_quy_tac_huyet_tuong()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        // Benh nhan A can huyet tuong: chi nguoi AB (va A - khong co o day)
        // duoc goi. Nguoi O o GAN hon: theo quy tac hong cau ho se duoc chon.
        TestDb.AddDonors(db, 6, 0.005, BloodGroup.O);
        var ab = TestDb.AddDonors(db, 6, 0.020, BloodGroup.AB);
        TestDb.AddDonors(db, 6, 0.030, BloodGroup.B);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 1, group: BloodGroup.A);
        r.Component = BloodComponent.Plasma;
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.True(res.IsFeasible);
        var allowed = ab.Select(d => d.Id).ToHashSet();
        Assert.NotEmpty(res.Selected);
        Assert.All(res.Selected, s => Assert.Contains(s.DonorId, allowed));
        Assert.Equal(6, res.EligibleCount);
    }

    [Fact]
    public async Task Dem_nguoi_dang_ban_theo_quy_tac_cua_che_pham()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddRequest(db, h);
        // Benh nhan A can huyet tuong: 2 nguoi AB phu hop, 1 nguoi O khong
        // (quy tac hong cau thi nguoc lai: chi nguoi O phu hop -> dem 1).
        foreach (var off in new[] { 0.010, 0.011 })
            TestDb.AddCall(db, other, TestDb.AddDonor(db, BloodGroup.AB, lngOffset: off), CallResponseStatus.Accepted);
        TestDb.AddCall(db, other, TestDb.AddDonor(db, BloodGroup.O, lngOffset: 0.02), CallResponseStatus.Accepted);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 1, group: BloodGroup.A);
        r.Component = BloodComponent.Plasma;
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.False(res.IsFeasible);
        var busy = Assert.Single(res.ExclusionBreakdown, e => e.Reason == BloodDispatch.Api.Services.DispatchService.BusyReason);
        Assert.Equal(2, busy.Count);
    }

    [Theory]
    [InlineData(BloodComponent.Plasma, 1)]      // gan tach 3 tuan truoc: du 2 tuan
    [InlineData(BloodComponent.WholeBlood, 0)]  // mau toan phan 3 tuan truoc: chua du 12 tuan
    [InlineData(null, 0)]                       // khong ro: tinh nhu mau toan phan
    public async Task Dieu_phoi_tinh_gian_cach_theo_loai_da_hien(BloodComponent? last, int eligible)
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        d.LastDonationDate = TestDb.Day(-21);
        d.LastDonationComponent = last;
        var r = TestDb.AddRequest(db, h);
        r.Component = BloodComponent.Platelets;
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.Equal(eligible, res.EligibleCount);
    }

    [Fact]
    public async Task Hien_xong_ghi_che_pham_va_lan_sau_tinh_gian_cach_2_tuan()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 2);   // chua du sau lan hien nay
        r.Component = BloodComponent.Platelets;
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        await Services.Dispatch(db, new RecordingNotifier()).ConfirmDonationAsync(r.Id, c.Id);

        var donor = await db.Donors.AsNoTracking().SingleAsync();
        Assert.Equal(BloodComponent.Platelets, donor.LastDonationComponent);
        var donation = await db.Donations.AsNoTracking().SingleAsync();
        Assert.Equal(BloodComponent.Platelets, donation.Component);
    }

    [Fact]
    public async Task Kho_noi_khac_dung_che_pham_cong_cac_lo_bo_qua_han()
    {
        using var db = TestDb.Create();
        var here = TestDb.AddHospital(db, "Noi dang can");
        var other = TestDb.AddHospital(db, "Benh vien ben canh");
        var third = TestDb.AddHospital(db, "Benh vien thu ba");
        TestDb.AddLot(db, other, 2, BloodComponent.Platelets, TestDb.Day(1));
        TestDb.AddLot(db, other, 3, BloodComponent.Platelets, TestDb.Day(3));
        TestDb.AddLot(db, other, 9, BloodComponent.Platelets, TestDb.Day(-1));   // qua han
        TestDb.AddLot(db, third, 9, BloodComponent.WholeBlood, TestDb.Day(9));   // sai che pham
        var r = TestDb.AddRequest(db, here, unitsNeeded: 2);
        r.Component = BloodComponent.Platelets;
        await db.SaveChangesAsync();

        // Khong co nguoi hien nao -> khong kha thi -> goi y kho noi khac
        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r.Id);

        Assert.False(res.IsFeasible);
        var hint = Assert.Single(res.InventoryHints);
        Assert.Equal("Benh vien ben canh", hint.HospitalName);
        Assert.Equal(5, hint.UnitsAvailable);
    }

    /// <summary>
    /// Mo phong mot lan dieu phoi khac lay 1 don vi cua lo NGAY truoc khi ta
    /// luu: ghi o DbContext khac, roi nem DbUpdateConcurrencyException nhu SQL
    /// Server bao khi concurrency token UnitsAvailable khong khop. Nem tu day
    /// de lan luu cua ta khong ghi gi - dung voi SQL Server (ca giao dich bi
    /// huy). CSDL bo nho tu kiem tra thi co the da ghi mot nua truoc khi bao loi.
    /// </summary>
    private sealed class TakeFromLotJustBeforeSave : SaveChangesInterceptor
    {
        private readonly string _db;
        private readonly Guid _lotId;
        private readonly int _times;
        private int _fired;
        public TakeFromLotJustBeforeSave(string db, Guid lotId, int times = 1)
        { _db = db; _lotId = lotId; _times = times; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            bool touchesLot = eventData.Context!.ChangeTracker.Entries<BloodInventory>()
                .Any(e => e.Entity.Id == _lotId && e.State == EntityState.Modified);

            if (touchesLot && _fired < _times)
            {
                _fired++;
                using var other = TestDb.Create(_db);
                var lot = await other.BloodInventories.FirstAsync(x => x.Id == _lotId, ct);
                lot.UnitsAvailable -= 1;
                await other.SaveChangesAsync(ct);
                throw new DbUpdateConcurrencyException("Lo vua bi lay o noi khac (gia lap).");
            }
            return result;
        }
    }

    [Fact]
    public async Task Hai_lan_dieu_phoi_tranh_lo_thi_doc_lai_va_khong_tru_sai()
    {
        var name = "bd-stock-race-" + Guid.NewGuid();
        Guid lotId, reqId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            lotId = TestDb.AddLot(seed, h, 3, expiry: TestDb.Day(10)).Id;
            reqId = TestDb.AddRequest(seed, h, unitsNeeded: 3).Id;
            await seed.SaveChangesAsync();
        }

        using var db = TestDb.Create(name, new TakeFromLotJustBeforeSave(name, lotId));
        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(reqId);

        // Lan dau trung (noi khac lay 1, con 2); thu lai doc 2, lay 2 -> lo ve
        // 0, khong am, khong tru trung. Con thieu 1, khong co nguoi hien.
        Assert.Contains("Da lay 2 don vi tu kho", res.Message);
        using var check = TestDb.Create(name);
        Assert.Equal(0, (await check.BloodInventories.SingleAsync()).UnitsAvailable);
        Assert.Equal(2, (await check.BloodRequests.SingleAsync()).UnitsFulfilled);
        Assert.Equal(-2, (await check.InventoryMovements.ToListAsync()).Sum(m => m.Delta));
    }

    [Fact]
    public async Task Tranh_lo_hai_lan_lien_tiep_thi_bao_bam_lai_khong_ghi_gi()
    {
        var name = "bd-stock-race2-" + Guid.NewGuid();
        Guid lotId, reqId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            lotId = TestDb.AddLot(seed, h, 5, expiry: TestDb.Day(10)).Id;
            reqId = TestDb.AddRequest(seed, h, unitsNeeded: 1).Id;
            await seed.SaveChangesAsync();
        }

        using var db = TestDb.Create(name, new TakeFromLotJustBeforeSave(name, lotId, times: 2));
        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(reqId);

        Assert.False(res.IsFeasible);
        Assert.Contains("Kho vua thay doi", res.Message);
        using var check = TestDb.Create(name);
        Assert.Equal(3, (await check.BloodInventories.SingleAsync()).UnitsAvailable);   // chi bi noi khac lay 2
        Assert.Equal(0, (await check.BloodRequests.SingleAsync()).UnitsFulfilled);
        Assert.Empty(await check.InventoryMovements.ToListAsync());
    }
}
