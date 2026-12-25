using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BloodDispatch.Tests.Dispatch;

// =====================================================================
// Muc 6.1 - mot nguoi khong bi nhieu benh vien goi cung luc.
// =====================================================================

public class BusyDonorTests
{
    /// <summary>Hai benh vien, moi benh vien mot yeu cau O+ dang mo.</summary>
    private static (Hospital H1, BloodRequest R1, Hospital H2, BloodRequest R2) TwoHospitals(
        Infrastructure.Data.AppDbContext db, int unitsR1 = 1)
    {
        var h1 = TestDb.AddHospital(db, "Benh vien 1");
        var h2 = TestDb.AddHospital(db, "Benh vien 2");
        return (h1, TestDb.AddRequest(db, h1, unitsNeeded: unitsR1), h2, TestDb.AddRequest(db, h2));
    }

    [Fact]
    public async Task Nguoi_dang_co_loi_goi_cho_o_benh_vien_khac_khong_duoc_goi()
    {
        using var db = TestDb.Create();
        var (_, r1, _, r2) = TwoHospitals(db);
        var x = TestDb.AddDonor(db, lngOffset: 0.001);            // gan nhat, re nhat
        TestDb.AddCall(db, r2, x, CallResponseStatus.Pending);    // con han
        TestDb.AddDonors(db, 8);
        await db.SaveChangesAsync();

        // Ghim x: neu x lot vao danh sach ung vien, bo giai BAT BUOC chon x.
        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(x.Id)).DispatchAsync(r1.Id);

        Assert.True(res.IsFeasible, res.Message);
        Assert.DoesNotContain(res.Selected, s => s.DonorId == x.Id);
        Assert.Equal(8, res.EligibleCount);
    }

    [Theory]
    [InlineData(RequestStatus.Open)]
    [InlineData(RequestStatus.Fulfilled)]   // du mau nhung nguoi do van dang tren duong den
    public async Task Nguoi_dang_tren_duong_den_o_benh_vien_khac_khong_duoc_goi(RequestStatus otherStatus)
    {
        using var db = TestDb.Create();
        var h1 = TestDb.AddHospital(db, "Benh vien 1");
        var h2 = TestDb.AddHospital(db, "Benh vien 2");
        var r1 = TestDb.AddRequest(db, h1);
        var r2 = TestDb.AddRequest(db, h2, status: otherStatus);
        var x = TestDb.AddDonor(db, lngOffset: 0.001);
        TestDb.AddCall(db, r2, x, CallResponseStatus.Accepted);
        TestDb.AddDonors(db, 8);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(x.Id)).DispatchAsync(r1.Id);

        Assert.True(res.IsFeasible, res.Message);
        Assert.DoesNotContain(res.Selected, s => s.DonorId == x.Id);
        Assert.Equal(8, res.EligibleCount);
    }

    [Fact]
    public async Task Loi_goi_cho_da_het_han_khong_lam_nguoi_do_ban_va_duoc_dong_khi_goi_moi()
    {
        using var db = TestDb.Create();
        var (_, r1, _, r2) = TwoHospitals(db);
        var x = TestDb.AddDonor(db, lngOffset: 0.001);
        var old = TestDb.AddCall(db, r2, x, CallResponseStatus.Pending);
        old.ExpiresAt = DateTimeOffset.Now.AddMinutes(-1);       // het han, tac vu nen chua quet
        TestDb.AddDonors(db, 8);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(x.Id)).DispatchAsync(r1.Id);

        Assert.True(res.IsFeasible, res.Message);
        Assert.Contains(res.Selected, s => s.DonorId == x.Id);

        var oldSaved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == old.Id);
        Assert.Equal(CallResponseStatus.Expired, oldSaved.ResponseStatus);
        // Bat bien cua chi muc UX_Calls_Donor_Live: x chi con dung mot loi goi song
        Assert.Equal(1, await db.Calls.CountAsync(c =>
            c.DonorId == x.Id
            && (c.ResponseStatus == CallResponseStatus.Pending || c.ResponseStatus == CallResponseStatus.Accepted)));
    }

    [Fact]
    public async Task Loi_goi_cho_cua_yeu_cau_da_dong_khong_lam_nguoi_do_ban()
    {
        using var db = TestDb.Create();
        var h1 = TestDb.AddHospital(db, "Benh vien 1");
        var h2 = TestDb.AddHospital(db, "Benh vien 2");
        var r1 = TestDb.AddRequest(db, h1);
        var r2 = TestDb.AddRequest(db, h2, status: RequestStatus.Failed);
        var x = TestDb.AddDonor(db, lngOffset: 0.001);
        var old = TestDb.AddCall(db, r2, x, CallResponseStatus.Pending);   // con han nhung ca da hong
        TestDb.AddDonors(db, 8);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(x.Id)).DispatchAsync(r1.Id);

        Assert.Contains(res.Selected, s => s.DonorId == x.Id);
        var oldSaved = await db.Calls.AsNoTracking().SingleAsync(c => c.Id == old.Id);
        Assert.Equal(CallResponseStatus.Expired, oldSaved.ResponseStatus);
    }

    [Fact]
    public async Task Khong_kha_thi_vi_moi_nguoi_deu_ban_thi_bao_ro_so_nguoi_phu_hop_dang_ban()
    {
        using var db = TestDb.Create();
        var (_, r1, _, r2) = TwoHospitals(db);
        foreach (var d in TestDb.AddDonors(db, 3))                       // O+ phu hop, dang ban
            TestDb.AddCall(db, r2, d, CallResponseStatus.Accepted);
        var incompatible = TestDb.AddDonor(db, BloodGroup.A, lngOffset: 0.02);   // A+ khong cho duoc O+
        TestDb.AddCall(db, r2, incompatible, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(r1.Id);

        Assert.False(res.IsFeasible);
        var busy = Assert.Single(res.ExclusionBreakdown, e => e.Reason == DispatchService.BusyReason);
        Assert.Equal(3, busy.Count);                 // khong dem nguoi khac nhom
        Assert.Contains("3 người phù hợp", res.Message);
        Assert.Empty(await db.CallRounds.Where(r => r.BloodRequestId == r1.Id).ToListAsync());
    }

    // -----------------------------------------------------------------
    // Ghi that bai vi xung dot (benh vien khac vua goi cung nguoi): CSDL bo
    // nho khong co chi muc co loc, nen gia lap loi bang interceptor.
    // -----------------------------------------------------------------
    private sealed class FailCallInserts : SaveChangesInterceptor
    {
        public int Remaining;
        public FailCallInserts(int times) => Remaining = times;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            var ctx = eventData.Context!;
            if (Remaining > 0 && ctx.ChangeTracker.Entries<Call>().Any(e => e.State == EntityState.Added))
            {
                Remaining--;
                // SqlException (ma 2601) khong tao tay duoc; dung loi concurrency -
                // cung nhanh "xung dot ghi" trong DispatchService.
                throw new DbUpdateConcurrencyException("Gia lap: benh vien khac vua ghi cung luc");
            }
            return base.SavingChangesAsync(eventData, result, ct);
        }
    }

    [Fact]
    public async Task Ghi_that_bai_mot_lan_thi_tu_giai_lai_va_thanh_cong()
    {
        var name = "bd-retry-" + Guid.NewGuid();
        Guid requestId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            requestId = TestDb.AddRequest(seed, h).Id;
            TestDb.AddDonors(seed, 8);
            await seed.SaveChangesAsync();
        }

        var failOnce = new FailCallInserts(1);
        using var db = TestDb.Create(name, failOnce);
        var notifier = new RecordingNotifier();

        var res = await Services.Dispatch(db, notifier).DispatchAsync(requestId);

        Assert.True(res.IsFeasible, res.Message);
        Assert.Equal(0, failOnce.Remaining);
        using var check = TestDb.Create(name);
        Assert.Equal(1, await check.CallRounds.CountAsync(r => r.BloodRequestId == requestId));
        await notifier.SettleAsync();
        Assert.Single(notifier.CallBatches);          // chi gui thong bao cho lan ghi thanh cong
    }

    [Fact]
    public async Task Ghi_that_bai_hai_lan_thi_bao_bam_lai_va_khong_de_lai_du_lieu_dang_do()
    {
        var name = "bd-retry2-" + Guid.NewGuid();
        Guid requestId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            requestId = TestDb.AddRequest(seed, h).Id;
            TestDb.AddDonors(seed, 8);
            await seed.SaveChangesAsync();
        }

        using var db = TestDb.Create(name, new FailCallInserts(2));
        var notifier = new RecordingNotifier();

        var res = await Services.Dispatch(db, notifier).DispatchAsync(requestId);

        Assert.False(res.IsFeasible);
        Assert.Contains("bấm điều phối lại", res.Message);
        using var check = TestDb.Create(name);
        Assert.Equal(0, await check.CallRounds.CountAsync(r => r.BloodRequestId == requestId));
        Assert.Equal(0, await check.Calls.CountAsync());
        await notifier.SettleAsync();
        Assert.Empty(notifier.CallBatches);
    }
}

public class WriteFailureNotMaskedTests
{
    private sealed class FailWithForeignKeyError : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<Call>().Any(e => e.State == EntityState.Added))
                throw new DbUpdateException("Gia lap: loi khoa ngoai (khong phai tranh chap)");
            return base.SavingChangesAsync(eventData, result, ct);
        }
    }

    [Fact]
    public async Task Loi_du_lieu_that_khong_bi_che_bang_thong_bao_bam_lai()
    {
        var name = "bd-fk-" + Guid.NewGuid();
        Guid requestId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            requestId = TestDb.AddRequest(seed, h).Id;
            TestDb.AddDonors(seed, 8);
            await seed.SaveChangesAsync();
        }

        using var db = TestDb.Create(name, new FailWithForeignKeyError());

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            Services.Dispatch(db, new RecordingNotifier()).DispatchAsync(requestId));
    }
}
