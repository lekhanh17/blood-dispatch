using System.Security.Claims;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BloodDispatch.Tests.Offers;

// =====================================================================
// Tinh nang C - nguoi hien chu dong dang ky hien tai benh vien.
// =====================================================================

internal static class OfferSeed
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    public static DateOnly Tomorrow => Today.AddDays(1);

    /// <summary>Nguoi hien du dieu kien (30 tuoi, 60 kg, chua hien) kem tai khoan.</summary>
    public static Donor Donor(AppDbContext db, string name = "Nguyen An", string? phone = "0901234567")
    {
        var d = TestDb.AddDonor(db);
        db.Users.Add(new ApplicationUser
        {
            Id = d.UserId, UserName = $"{d.Id}@t", Email = $"{d.Id}@t",
            FullName = name, PhoneNumber = phone, CreatedAt = DateTimeOffset.Now
        });
        return d;
    }

    /// <summary>Dang ky dat san trang thai (bo qua kiem tra) - de dung tinh huong.</summary>
    public static DonationOffer Offer(AppDbContext db, Donor d, Hospital h, OfferStatus status,
        DateTimeOffset? windowStart = null, DateTimeOffset? scheduledAt = null)
    {
        var start = windowStart ?? OfferRules.Window(Tomorrow, OfferSlot.Morning).Start;
        var o = new DonationOffer
        {
            Id = Guid.NewGuid(), DonorId = d.Id, HospitalId = h.Id,
            PreferredDate = DateOnly.FromDateTime(start.LocalDateTime), Slot = OfferSlot.Morning,
            WindowStart = start, WindowEnd = start.AddHours(4),
            Status = status, CreatedAt = DateTimeOffset.Now.AddHours(-1),
            ScheduledAt = status == OfferStatus.Accepted ? scheduledAt ?? start : null
        };
        db.DonationOffers.Add(o);
        return o;
    }
}

public class OfferRulesTests
{
    [Fact]
    public void Khung_gio_sang_chieu_theo_gio_dia_phuong()
    {
        var d = new DateOnly(2026, 12, 23);
        var (s, e) = OfferRules.Window(d, OfferSlot.Morning);
        Assert.Equal(new DateTime(2026, 12, 23, 7, 30, 0), s.LocalDateTime);
        Assert.Equal(new DateTime(2026, 12, 23, 11, 30, 0), e.LocalDateTime);
        var (s2, e2) = OfferRules.Window(d, OfferSlot.Afternoon);
        Assert.Equal(13, s2.LocalDateTime.Hour);
        Assert.Equal(16, e2.LocalDateTime.Hour);
        Assert.Equal("Sáng 07:30–11:30", OfferRules.SlotOf(OfferSlot.Morning).Text);
    }

    [Fact]
    public void Dang_ky_con_song_va_trang_thai_hien_thi()
    {
        var now = DateTimeOffset.Now;
        Assert.True(OfferRules.IsActive(OfferStatus.Pending, now.AddMinutes(1), now));
        Assert.False(OfferRules.IsActive(OfferStatus.Pending, now, now));
        Assert.True(OfferRules.IsActive(OfferStatus.Accepted, now.AddHours(-11), now));
        Assert.False(OfferRules.IsActive(OfferStatus.Accepted, now.AddHours(-12), now));
        Assert.False(OfferRules.IsActive(OfferStatus.Completed, now.AddDays(1), now));

        Assert.Equal(OfferStatus.Expired, OfferRules.Effective(OfferStatus.Pending, now, now));
        Assert.Equal(OfferStatus.Pending, OfferRules.Effective(OfferStatus.Pending, now.AddSeconds(1), now));
        Assert.Equal(OfferStatus.Accepted, OfferRules.Effective(OfferStatus.Accepted, now.AddDays(-1), now));
    }

    [Fact]
    public void Ly_do_tu_choi()
    {
        Assert.True(OfferRules.IsValidReason("enoughstock"));
        Assert.False(OfferRules.IsValidReason("Sick"));
        Assert.False(OfferRules.IsValidReason(" "));
        Assert.Equal("EnoughStock", OfferRules.NormalizeReason(" enoughSTOCK "));
        Assert.Equal("Bệnh viện đã đủ máu nhóm này", OfferRules.DescribeReason("EnoughStock"));
        Assert.Null(OfferRules.DescribeReason(null));
    }

    [Fact]
    public void Dieu_kien_ho_so()
    {
        using var db = TestDb.Create();
        var d = TestDb.AddDonor(db);
        var day = OfferSeed.Tomorrow;
        var start = OfferRules.Window(day, OfferSlot.Morning).Start;

        Assert.Null(OfferService.ProfileProblem(d, day, start));

        d.LastDonationDate = day.AddDays(-30);
        Assert.Contains("hiến lại từ ngày", OfferService.ProfileProblem(d, day, start));
        d.LastDonationDate = day.AddDays(-84);
        Assert.Null(OfferService.ProfileProblem(d, day, start));

        // Muc 6.4: sau gan tach tieu cau chi can 14 ngay
        d.LastDonationDate = day.AddDays(-14);
        d.LastDonationComponent = BloodComponent.Platelets;
        Assert.Null(OfferService.ProfileProblem(d, day, start));
        d.LastDonationDate = null;

        d.DeferredUntil = start.AddDays(3);
        Assert.Contains("tạm hoãn", OfferService.ProfileProblem(d, day, start));
        d.DeferredUntil = start.AddMinutes(-1);
        Assert.Null(OfferService.ProfileProblem(d, day, start));

        d.HealthEligible = false;
        Assert.Contains("sức khỏe", OfferService.ProfileProblem(d, day, start));
        d.HealthEligible = true;

        d.DateOfBirth = day.AddYears(-17);
        Assert.Contains("Độ tuổi", OfferService.ProfileProblem(d, day, start));
        d.DateOfBirth = day.AddYears(-61);
        Assert.Contains("Độ tuổi", OfferService.ProfileProblem(d, day, start));
        d.DateOfBirth = day.AddYears(-30);

        d.WeightKg = 44;   // nam: toi thieu 45 kg
        Assert.Contains("Cân nặng", OfferService.ProfileProblem(d, day, start));
    }
}

public class DonorOfferTests
{
    [Fact]
    public async Task Dang_ky_thanh_cong_va_bao_benh_vien()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();
        var n = new RecordingNotifier();
        var svc = Services.Offers(db, n);

        var mine = await svc.CreateAsync(d.UserId,
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Tomorrow, Slot = OfferSlot.Afternoon });

        Assert.Equal("Pending", mine.Status);
        Assert.Equal(h.Name, mine.HospitalName);
        Assert.True(mine.CanCancel);
        Assert.Equal("Chiều 13:30–16:30", mine.SlotText);

        var saved = await db.DonationOffers.AsNoTracking().SingleAsync();
        var (s, e) = OfferRules.Window(OfferSeed.Tomorrow, OfferSlot.Afternoon);
        Assert.Equal(s, saved.WindowStart);
        Assert.Equal(e, saved.WindowEnd);

        await svc.BackgroundWork;
        var msg = Assert.Single(n.HospitalMessages);
        Assert.Equal(h.Id, msg.HospitalId);
        Assert.Contains("O+", msg.Body);
        Assert.Equal("offer", msg.Data["type"]);
        Assert.Equal(saved.Id.ToString(), msg.Data["offerId"]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public async Task Ngoai_7_ngay_toi_thi_400(int days)
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => Services.Offers(db, new RecordingNotifier()).CreateAsync(d.UserId,
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Today.AddDays(days), Slot = OfferSlot.Morning }));
        Assert.Empty(db.DonationOffers);
    }

    [Fact]
    public async Task Ngay_cuoi_trong_cua_so_van_duoc()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();

        await Services.Offers(db, new RecordingNotifier()).CreateAsync(d.UserId,
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Today.AddDays(6), Slot = OfferSlot.Morning });
        Assert.Single(db.DonationOffers);
    }

    [Fact]
    public async Task Khung_gio_sai_benh_vien_sai_va_khong_phai_nguoi_hien()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateAsync(d.UserId,
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Tomorrow, Slot = (OfferSlot)9 }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.CreateAsync(d.UserId,
            new CreateOfferDto { HospitalId = Guid.NewGuid(), PreferredDate = OfferSeed.Tomorrow, Slot = OfferSlot.Morning }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.CreateAsync(Guid.NewGuid(),
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Tomorrow, Slot = OfferSlot.Morning }));
    }

    [Fact]
    public async Task Chua_du_gian_cach_hoac_dang_den_ca_cap_cuu_hoac_da_co_dang_ky_thi_409()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var gap = OfferSeed.Donor(db, "A");
        gap.LastDonationDate = OfferSeed.Today.AddDays(-20);
        var busy = OfferSeed.Donor(db, "B");
        var r = TestDb.AddRequest(db, h);
        TestDb.AddCall(db, r, busy, CallResponseStatus.Accepted);
        var twice = OfferSeed.Donor(db, "C");
        OfferSeed.Offer(db, twice, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());
        var dto = new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Tomorrow, Slot = OfferSlot.Morning };

        var e1 = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateAsync(gap.UserId, dto));
        Assert.Contains("hiến lại từ ngày", e1.Message);
        var e2 = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateAsync(busy.UserId, dto));
        Assert.Contains("đường tới một ca cấp cứu", e2.Message);
        var e3 = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreateAsync(twice.UserId, dto));
        Assert.Contains("đã có một đăng ký", e3.Message);

        Assert.Equal(1, await db.DonationOffers.CountAsync());
    }

    [Fact]
    public async Task Dang_ky_cu_qua_han_khong_chan_va_duoc_dong_lai()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var pastStart = DateTimeOffset.Now.AddHours(-6);
        var oldPending = OfferSeed.Offer(db, d, h, OfferStatus.Pending, windowStart: pastStart);
        var oldAccepted = OfferSeed.Offer(db, d, h, OfferStatus.Accepted, windowStart: DateTimeOffset.Now.AddDays(-2));
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        var mine = await svc.MineAsync(d.UserId);
        var shown = mine.Single(m => m.Id == oldPending.Id);
        Assert.Equal("Expired", shown.Status);
        Assert.False(shown.CanCancel);

        await svc.CreateAsync(d.UserId,
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Tomorrow, Slot = OfferSlot.Morning });

        var all = await db.DonationOffers.AsNoTracking().ToListAsync();
        Assert.Equal(OfferStatus.Expired, all.Single(o => o.Id == oldPending.Id).Status);
        Assert.Equal(OfferStatus.Expired, all.Single(o => o.Id == oldAccepted.Id).Status);
        Assert.Single(all, o => o.Status == OfferStatus.Pending);
    }

    [Fact]
    public async Task Kiem_tra_truoc_ngay_som_nhat_duoc_dang_ky()
    {
        using var db = TestDb.Create();
        var free = OfferSeed.Donor(db, "A");
        var soon = OfferSeed.Donor(db, "B");
        soon.LastDonationDate = OfferSeed.Today.AddDays(-80);       // duoc hien lai sau 4 ngay
        var later = OfferSeed.Donor(db, "C");
        later.LastDonationDate = OfferSeed.Today.AddDays(-30);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        var a = await svc.EligibilityAsync(free.UserId);
        Assert.True(a.CanOffer);
        Assert.Null(a.Reason);
        Assert.NotNull(a.EarliestDate);
        Assert.True(a.EarliestDate <= OfferSeed.Tomorrow);
        Assert.Equal(OfferSeed.Today.AddDays(6), a.LatestDate);
        Assert.Equal(2, a.Slots.Count);
        Assert.Equal("07:30", a.Slots[0].Start);

        var b = await svc.EligibilityAsync(soon.UserId);
        Assert.True(b.CanOffer);
        Assert.Equal(OfferSeed.Today.AddDays(4), b.EarliestDate);
        Assert.Equal(OfferSeed.Today.AddDays(4), b.NextEligibleDate);

        var c = await svc.EligibilityAsync(later.UserId);
        Assert.False(c.CanOffer);
        Assert.Null(c.EarliestDate);
        Assert.Contains("hiến lại từ ngày", c.Reason);
    }

    [Fact]
    public async Task Huy_dang_ky_da_hen_thi_bao_benh_vien_huy_lan_hai_409()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var n = new RecordingNotifier();
        var svc = Services.Offers(db, n);

        var res = await svc.CancelByDonorAsync(d.UserId, o.Id);
        Assert.Equal("Cancelled", res.Status);
        Assert.False(res.CanCancel);
        await svc.BackgroundWork;
        Assert.Single(n.HospitalMessages);

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CancelByDonorAsync(d.UserId, o.Id));
    }

    [Fact]
    public async Task Huy_dang_ky_dang_cho_thi_khong_bao_va_khong_huy_duoc_cua_nguoi_khac()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db, "A");
        var other = OfferSeed.Donor(db, "B");
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Pending);
        await db.SaveChangesAsync();
        var n = new RecordingNotifier();
        var svc = Services.Offers(db, n);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.CancelByDonorAsync(other.UserId, o.Id));
        await svc.CancelByDonorAsync(d.UserId, o.Id);
        await svc.BackgroundWork;
        Assert.Empty(n.HospitalMessages);
    }
}

public class HospitalOfferTests
{
    [Fact]
    public async Task Hop_thu_chi_cua_benh_vien_minh_quan_tri_thay_het()
    {
        using var db = TestDb.Create();
        var h1 = TestDb.AddHospital(db, "BV 1");
        var h2 = TestDb.AddHospital(db, "BV 2");
        var a = OfferSeed.Donor(db, "A");
        var b = OfferSeed.Donor(db, "B");
        var o1 = OfferSeed.Offer(db, a, h1, OfferStatus.Pending);
        OfferSeed.Offer(db, b, h2, OfferStatus.Pending);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        var mine = await svc.InboxAsync(h1.Id);
        var one = Assert.Single(mine);
        Assert.Equal(o1.Id, one.Id);
        Assert.Equal("A", one.DonorName);
        Assert.Equal("0901234567", one.DonorPhone);
        Assert.Equal("O+", one.BloodGroupText);
        Assert.True(one.EligibleNow);

        Assert.Equal(2, (await svc.InboxAsync(null)).Count);
    }

    [Fact]
    public async Task Hop_thu_kiem_lai_dieu_kien_va_sap_viec_can_lam_truoc()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donatedMeanwhile = OfferSeed.Donor(db, "A");
        donatedMeanwhile.LastDonationDate = OfferSeed.Today;
        var accepted = OfferSeed.Donor(db, "B");
        var expired = OfferSeed.Donor(db, "C");
        var pending = OfferSeed.Offer(db, donatedMeanwhile, h, OfferStatus.Pending);
        var acc = OfferSeed.Offer(db, accepted, h, OfferStatus.Accepted);
        OfferSeed.Offer(db, expired, h, OfferStatus.Pending, windowStart: DateTimeOffset.Now.AddHours(-6));
        await db.SaveChangesAsync();

        var list = await Services.Offers(db, new RecordingNotifier()).InboxAsync(h.Id);

        Assert.Equal(new[] { pending.Id, acc.Id }, list.Select(x => x.Id));
        Assert.False(list[0].EligibleNow);
        Assert.Contains("hiến lại từ ngày", list[0].IneligibleReason);
        Assert.True(list[1].EligibleNow);
    }

    [Fact]
    public async Task Hop_thu_bao_nguoi_dang_tren_duong_toi_ca_cap_cuu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var busy = OfferSeed.Donor(db, "A");
        var free = OfferSeed.Donor(db, "B");
        var r = TestDb.AddRequest(db, h);
        TestDb.AddCall(db, r, busy, CallResponseStatus.Accepted);
        TestDb.AddCall(db, r, free, CallResponseStatus.Declined);
        var o1 = OfferSeed.Offer(db, busy, h, OfferStatus.Pending);
        var o2 = OfferSeed.Offer(db, free, h, OfferStatus.Pending);
        await db.SaveChangesAsync();

        var list = (await Services.Offers(db, new RecordingNotifier()).InboxAsync(h.Id)).ToDictionary(x => x.Id);
        Assert.False(list[o1.Id].EligibleNow);
        Assert.Contains("trên đường tới", list[o1.Id].IneligibleReason);
        Assert.True(list[o2.Id].EligibleNow);
    }

    [Fact]
    public async Task Hop_thu_goi_y_yeu_cau_tinh_vao_duoc()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "BV khac");
        var d = OfferSeed.Donor(db);                      // O+
        var good = TestDb.AddRequest(db, h, unitsNeeded: 2, group: BloodGroup.A, rh: RhFactor.Positive);
        var negative = TestDb.AddRequest(db, h, group: BloodGroup.O, rh: RhFactor.Negative);   // O+ khong cho O-
        var platelets = TestDb.AddRequest(db, h);
        platelets.Component = BloodComponent.Platelets;
        TestDb.AddRequest(db, other);
        TestDb.AddRequest(db, h, status: RequestStatus.Fulfilled);
        var full = TestDb.AddRequest(db, h, unitsNeeded: 1);
        full.UnitsFulfilled = 1;
        OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();

        var item = Assert.Single(await Services.Offers(db, new RecordingNotifier()).InboxAsync(h.Id));
        var option = Assert.Single(item.CompatibleRequests);
        Assert.Equal(good.Id, option.RequestId);
        Assert.Equal("A+", option.BloodGroupText);
        Assert.Equal(2, option.UnitsRemaining);
        Assert.DoesNotContain(item.CompatibleRequests, x => x.RequestId == negative.Id);
    }

    [Fact]
    public async Task Nhan_lich_mac_dinh_dau_khung_gio_va_bao_nguoi_hien()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Pending);
        await db.SaveChangesAsync();
        var n = new RecordingNotifier();
        var svc = Services.Offers(db, n);
        var me = Guid.NewGuid();

        var res = await svc.AcceptAsync(o.Id, h.Id, null, me);

        Assert.Equal("Accepted", res.Status);
        Assert.Equal(o.WindowStart, res.ScheduledAt);
        var saved = await db.DonationOffers.AsNoTracking().SingleAsync();
        Assert.Equal(me, saved.RespondedByUserId);
        Assert.NotNull(saved.RespondedAt);

        await svc.BackgroundWork;
        var msg = Assert.Single(n.DonorMessages);
        Assert.Equal(d.Id, msg.DonorId);
        Assert.Contains("07:30", msg.Body);
        Assert.Contains(h.Name, msg.Body);

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.AcceptAsync(o.Id, h.Id, null, me));
    }

    [Fact]
    public async Task Nhan_lich_gio_ngoai_khung_400_benh_vien_khac_404_nguoi_hien_vua_hien_409()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "BV khac");
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Pending);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        await Assert.ThrowsAsync<ArgumentException>(() => svc.AcceptAsync(o.Id, h.Id, o.WindowEnd.AddMinutes(1), null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.AcceptAsync(o.Id, h.Id, o.WindowStart.AddMinutes(-1), null));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => svc.AcceptAsync(o.Id, other.Id, null, null));

        // Gio ben trong khung: duoc
        var inside = o.WindowStart.AddHours(2);
        d.LastDonationDate = OfferSeed.Today;
        await db.SaveChangesAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.AcceptAsync(o.Id, h.Id, inside, null));
        Assert.StartsWith("Người hiến có thể hiến lại", ex.Message);

        d.LastDonationDate = null;
        await db.SaveChangesAsync();
        var ok = await svc.AcceptAsync(o.Id, h.Id, inside, null);
        Assert.Equal(inside, ok.ScheduledAt);
    }

    [Fact]
    public async Task Nhan_lich_dang_ky_da_qua_khung_gio_thi_409()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Pending, windowStart: DateTimeOffset.Now.AddHours(-6));
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Services.Offers(db, new RecordingNotifier()).AcceptAsync(o.Id, h.Id, null, null));
        Assert.Contains("qua khung giờ", ex.Message);
    }

    private sealed class CancelJustBeforeSave(string db, Guid offerId) : SaveChangesInterceptor
    {
        private bool _fired;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (!_fired)
            {
                _fired = true;
                using var other = TestDb.Create(db);
                var o = await other.DonationOffers.FirstAsync(x => x.Id == offerId, ct);
                o.Status = OfferStatus.Cancelled;
                await other.SaveChangesAsync(ct);
            }
            return result;
        }
    }

    [Fact]
    public async Task Nguoi_hien_huy_dung_luc_benh_vien_bam_nhan_thi_409()
    {
        var name = "bd-offer-race-" + Guid.NewGuid();
        Guid offerId, hospitalId;
        using (var seed = TestDb.Create(name))
        {
            var h = TestDb.AddHospital(seed);
            var d = OfferSeed.Donor(seed);
            var o = OfferSeed.Offer(seed, d, h, OfferStatus.Pending);
            await seed.SaveChangesAsync();
            (offerId, hospitalId) = (o.Id, h.Id);
        }

        using var db = TestDb.Create(name, new CancelJustBeforeSave(name, offerId));
        var n = new RecordingNotifier();
        var svc = Services.Offers(db, n);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.AcceptAsync(offerId, hospitalId, null, null));
        Assert.Contains("vừa được cập nhật", ex.Message);

        await svc.BackgroundWork;
        Assert.Empty(n.DonorMessages);
        using var check = TestDb.Create(name);
        Assert.Equal(OfferStatus.Cancelled, (await check.DonationOffers.SingleAsync()).Status);
    }

    [Fact]
    public async Task Tu_choi_luu_ma_chuan_va_bao_ly_do()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Pending);
        await db.SaveChangesAsync();
        var n = new RecordingNotifier();
        var svc = Services.Offers(db, n);

        await Assert.ThrowsAsync<ArgumentException>(() => svc.DeclineAsync(o.Id, h.Id, "Ban", null));

        var res = await svc.DeclineAsync(o.Id, h.Id, "enoughstock", null);
        Assert.Equal("Declined", res.Status);
        Assert.Equal("EnoughStock", (await db.DonationOffers.AsNoTracking().SingleAsync()).DeclineReason);

        await svc.BackgroundWork;
        var msg = Assert.Single(n.DonorMessages);
        Assert.Contains("đã đủ máu", msg.Body);
        Assert.Equal("Bệnh viện chưa nhận được lịch hiến máu", msg.Title);

        // Nguoi hien thay ly do trong "dang ky cua toi"
        var mine = Assert.Single(await svc.MineAsync(d.UserId));
        Assert.Equal("Bệnh viện đã đủ máu nhóm này", mine.DeclineReasonText);

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DeclineAsync(o.Id, h.Id, "Other", null));
    }

    [Fact]
    public async Task Huy_lich_da_hen_thi_bao_nguoi_hien_la_huy_lich()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var n = new RecordingNotifier();
        var svc = Services.Offers(db, n);

        await svc.DeclineAsync(o.Id, h.Id, "NoCapacity", null);
        await svc.BackgroundWork;
        Assert.Equal("Bệnh viện hủy lịch hẹn hiến máu", Assert.Single(n.DonorMessages).Title);
    }

    [Fact]
    public async Task Da_hien_tao_lan_hien_va_tinh_vao_yeu_cau()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 2);
        r.UnitsFulfilled = 1;
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        var res = await svc.CompleteAsync(o.Id, h.Id, r.Id, null);

        Assert.Equal("Completed", res.Status);
        Assert.True(res.CountedTowardRequest);
        Assert.Equal("Fulfilled", res.RequestStatus);
        Assert.NotNull(res.DonationId);

        var don = await db.Donations.AsNoTracking().SingleAsync();
        Assert.Equal(res.DonationId, don.Id);
        Assert.Equal(r.Id, don.BloodRequestId);
        Assert.Equal(h.Id, don.HospitalId);
        Assert.Equal(BloodComponent.WholeBlood, don.Component);

        var req = await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(2, req.UnitsFulfilled);
        Assert.Equal(RequestStatus.Fulfilled, req.Status);
        Assert.NotNull(req.ClosedAt);

        var donor = await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id);
        Assert.Equal(OfferSeed.Today, donor.LastDonationDate);
        Assert.Equal(BloodComponent.WholeBlood, donor.LastDonationComponent);

        var saved = await db.DonationOffers.AsNoTracking().SingleAsync();
        Assert.Equal(don.Id, saved.DonationId);
        Assert.Equal(r.Id, saved.BloodRequestId);

        // Lan hien moi ghi duoc ket qua xet nghiem (tinh nang B)
        var test = await new BloodTestService(db).RecordAsync(don.Id, BloodGroup.O, RhFactor.Positive, h.Id, null);
        Assert.True(test.Matched);
    }

    [Fact]
    public async Task Da_hien_khong_tinh_vao_yeu_cau_nao()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 3);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();

        var res = await Services.Offers(db, new RecordingNotifier()).CompleteAsync(o.Id, h.Id, null, null);

        Assert.False(res.CountedTowardRequest);
        Assert.Null((await db.Donations.AsNoTracking().SingleAsync()).BloodRequestId);
        Assert.Equal(0, (await db.BloodRequests.AsNoTracking().SingleAsync(x => x.Id == r.Id)).UnitsFulfilled);
    }

    [Fact]
    public async Task Da_hien_voi_yeu_cau_khong_hop_le_thi_khong_ghi_gi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var other = TestDb.AddHospital(db, "BV khac");
        var d = OfferSeed.Donor(db);                                    // O+
        var foreign = TestDb.AddRequest(db, other);
        var platelets = TestDb.AddRequest(db, h);
        platelets.Component = BloodComponent.Platelets;
        var negative = TestDb.AddRequest(db, h, rh: RhFactor.Negative);
        var closed = TestDb.AddRequest(db, h, status: RequestStatus.Cancelled);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        await Assert.ThrowsAsync<ArgumentException>(() => svc.CompleteAsync(o.Id, h.Id, foreign.Id, null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CompleteAsync(o.Id, h.Id, Guid.NewGuid(), null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CompleteAsync(o.Id, h.Id, platelets.Id, null));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CompleteAsync(o.Id, h.Id, negative.Id, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CompleteAsync(o.Id, h.Id, closed.Id, null));

        Assert.Empty(db.Donations);
        Assert.Equal(OfferStatus.Accepted, (await db.DonationOffers.AsNoTracking().SingleAsync()).Status);
        Assert.Null((await db.Donors.AsNoTracking().SingleAsync(x => x.Id == d.Id)).LastDonationDate);
    }

    [Fact]
    public async Task Da_hien_khi_chua_hen_hoac_vua_hien_noi_khac_thi_409()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = OfferSeed.Donor(db, "A");
        var b = OfferSeed.Donor(db, "B");
        b.LastDonationDate = OfferSeed.Today.AddDays(-2);
        var pending = OfferSeed.Offer(db, a, h, OfferStatus.Pending);
        var accepted = OfferSeed.Offer(db, b, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CompleteAsync(pending.Id, h.Id, null, null));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CompleteAsync(accepted.Id, h.Id, null, null));
        Assert.Contains("chưa đủ giãn cách", ex.Message);
        Assert.Empty(db.Donations);
    }

    [Fact]
    public async Task Khong_den_chi_sau_gio_hen()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = OfferSeed.Donor(db, "A");
        var b = OfferSeed.Donor(db, "B");
        var future = OfferSeed.Offer(db, a, h, OfferStatus.Accepted);
        var started = DateTimeOffset.Now.AddHours(-2);
        var past = OfferSeed.Offer(db, b, h, OfferStatus.Accepted, windowStart: started, scheduledAt: started);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.NoShowAsync(future.Id, h.Id));
        Assert.Contains("Chưa tới giờ hẹn", ex.Message);

        var res = await svc.NoShowAsync(past.Id, h.Id);
        Assert.Equal("NoShow", res.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.NoShowAsync(past.Id, h.Id));
    }

    [Fact]
    public async Task Hop_thu_hien_lan_hien_xong_de_ghi_xet_nghiem()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var svc = Services.Offers(db, new RecordingNotifier());
        var res = await svc.CompleteAsync(o.Id, h.Id, null, null);

        var item = Assert.Single(await svc.InboxAsync(h.Id));
        Assert.Equal("Completed", item.Status);
        Assert.Equal(res.DonationId, item.DonationId);
        Assert.False(item.BloodTestRecorded);

        await new BloodTestService(db).RecordAsync(res.DonationId!.Value, BloodGroup.O, RhFactor.Positive, h.Id, null);
        Assert.True(Assert.Single(await svc.InboxAsync(h.Id)).BloodTestRecorded);
    }
}

public class OfferDispatchInteractionTests
{
    [Fact]
    public async Task Nguoi_da_hen_hien_khong_bi_bo_giai_goi_o_ca_khac()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donors = TestDb.AddDonors(db, 8);
        var booked = donors[0];
        var other = TestDb.AddHospital(db, "BV khac");
        OfferSeed.Offer(db, booked, other, OfferStatus.Accepted);
        var r = TestDb.AddRequest(db, h);
        await db.SaveChangesAsync();

        // Ep goi ca nguoi da hen: van bi loai vi dang ban
        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(booked.Id)).DispatchAsync(r.Id);

        Assert.DoesNotContain(res.Selected, s => s.DonorId == booked.Id);
    }

    [Fact]
    public async Task Lich_hen_da_xong_hoac_qua_khung_gio_thi_khong_con_ban()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var donors = TestDb.AddDonors(db, 8);
        var a = donors[0];
        var b = donors[1];
        OfferSeed.Offer(db, a, h, OfferStatus.Accepted, windowStart: DateTimeOffset.Now.AddHours(-8));
        OfferSeed.Offer(db, b, h, OfferStatus.Pending);
        var r = TestDb.AddRequest(db, h);
        await db.SaveChangesAsync();

        var res = await Services.Dispatch(db, new RecordingNotifier(), Services.Pin(a.Id, b.Id)).DispatchAsync(r.Id);

        Assert.Contains(res.Selected, s => s.DonorId == a.Id);
        Assert.Contains(res.Selected, s => s.DonorId == b.Id);   // Pending khong chan
    }
}

public class OfferApiTests
{
    private static ControllerContext As(params Claim[] claims) => new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) }
    };

    private static OffersController Api(AppDbContext db, ControllerContext ctx) =>
        new(Services.Offers(db, new RecordingNotifier())) { ControllerContext = ctx };

    [Fact]
    public async Task Ma_loi_400_404_409_va_thieu_dang_nhap_401()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        OfferSeed.Offer(db, d, h, OfferStatus.Accepted);
        await db.SaveChangesAsync();
        var donor = Api(db, As(new Claim(ClaimTypes.NameIdentifier, d.UserId.ToString())));

        Assert.IsType<BadRequestObjectResult>((await donor.Create(
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Today.AddDays(30), Slot = OfferSlot.Morning }, default)).Result);
        Assert.IsType<NotFoundObjectResult>((await donor.Create(
            new CreateOfferDto { HospitalId = Guid.NewGuid(), PreferredDate = OfferSeed.Tomorrow, Slot = OfferSlot.Morning }, default)).Result);
        Assert.IsType<ConflictObjectResult>((await donor.Create(
            new CreateOfferDto { HospitalId = h.Id, PreferredDate = OfferSeed.Tomorrow, Slot = OfferSlot.Morning }, default)).Result);

        var anonymous = Api(db, As());
        Assert.IsType<UnauthorizedResult>((await anonymous.Mine(default)).Result);
        Assert.IsType<UnauthorizedResult>((await anonymous.Eligibility(default)).Result);
    }

    [Fact]
    public async Task Dieu_phoi_vien_chua_gan_benh_vien_khong_thay_gi_quan_tri_thay_het()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = OfferSeed.Donor(db);
        var o = OfferSeed.Offer(db, d, h, OfferStatus.Pending);
        await db.SaveChangesAsync();

        var noHospital = Api(db, As(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, "Dispatcher")));
        Assert.IsType<NotFoundObjectResult>((await noHospital.Inbox(default)).Result);
        Assert.IsType<NotFoundObjectResult>((await noHospital.Accept(o.Id, new AcceptOfferDto(), default)).Result);

        var other = TestDb.AddHospital(db, "BV khac");
        await db.SaveChangesAsync();
        var otherDispatcher = Api(db, As(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, "Dispatcher"), new Claim("hospitalId", other.Id.ToString())));
        Assert.IsType<NotFoundObjectResult>((await otherDispatcher.Decline(o.Id, new DeclineOfferDto { ReasonCode = "Other" }, default)).Result);

        var admin = Api(db, As(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, "Admin"), new Claim("hospitalId", other.Id.ToString())));
        var inbox = Assert.IsType<List<InboxOfferDto>>(Assert.IsType<OkObjectResult>((await admin.Inbox(default)).Result).Value);
        Assert.Single(inbox);
        Assert.IsType<OkObjectResult>((await admin.Accept(o.Id, new AcceptOfferDto(), default)).Result);
    }
}
