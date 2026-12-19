using System.Security.Claims;
using System.Text.Json;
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

namespace BloodDispatch.Tests.Arrival;

// =====================================================================
// Muc 6.9 - tang HTTP va man hinh dieu phoi:
//   - API nguoi hien: ma tra ve 200 / 204 / 400 / 404 / 409
//   - Quet QR: thay phieu khai truoc, gio den, so lan da hien
//   - Chi tiet yeu cau: gio den du kien, trang thai phieu (khong lo chi tiet)
//   - Don phieu cu sau 24 gio
// =====================================================================

public class ArrivalViewsTests
{
    private static ClaimsPrincipal AsDonor(Donor d) => new(new ClaimsIdentity(
        new[] { new Claim(ClaimTypes.NameIdentifier, d.UserId.ToString()) }, "test"));

    private static ClaimsPrincipal AsDispatcherOf(Hospital h) => new(new ClaimsIdentity(new[]
    {
        new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
        new Claim(ClaimTypes.Role, "Dispatcher"),
        new Claim("hospitalId", h.Id.ToString())
    }, "test"));

    private static CallsController Calls(AppDbContext db, Donor asDonor) =>
        new(db, Services.Dispatch(db, new RecordingNotifier()))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = AsDonor(asDonor) }
            }
        };

    private static ArrivalPrepService Prep(AppDbContext db) =>
        ArrivalPrepServiceTests.Prep(db, new RecordingNotifier());

    private static PreScreeningSubmitDto Good(bool consent = true) =>
        new() { Answers = PreScreeningFormTests.AllGood(), Consent = consent };

    private static int StatusOf<T>(ActionResult<T> r) => r.Result switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => -1
    };

    // ---------------------------------------------------------------
    // API nguoi hien
    // ---------------------------------------------------------------

    [Fact]
    public async Task Api_gui_phieu_tra_dung_ma_loi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var other = TestDb.AddDonor(db, lngOffset: 0.02);
        var r = TestDb.AddRequest(db, h);
        var mine = TestDb.AddCall(db, r, me, CallResponseStatus.Accepted);
        var pending = TestDb.AddCall(db, TestDb.AddRequest(db, h), me, CallResponseStatus.Pending);
        var theirs = TestDb.AddCall(db, r, other, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();
        var api = Calls(db, me);

        Assert.Equal(400, StatusOf(await api.SubmitPreScreening(mine.Id, Good(consent: false), Prep(db), default)));
        Assert.Equal(400, StatusOf(await api.SubmitPreScreening(mine.Id, new PreScreeningSubmitDto { Consent = true }, Prep(db), default)));
        Assert.Equal(404, StatusOf(await api.SubmitPreScreening(theirs.Id, Good(), Prep(db), default)));
        Assert.Equal(409, StatusOf(await api.SubmitPreScreening(pending.Id, Good(), Prep(db), default)));

        var ok = await api.SubmitPreScreening(mine.Id, Good(), Prep(db), default);
        Assert.Equal(200, StatusOf(ok));
        Assert.False(Assert.IsType<PreScreeningResultDto>(((OkObjectResult)ok.Result!).Value).Flagged);
    }

    [Fact]
    public async Task Api_doc_phieu_204_khi_chua_khai_200_khi_da_khai_404_khi_cua_nguoi_khac()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var other = TestDb.AddDonor(db, lngOffset: 0.02);
        var r = TestDb.AddRequest(db, h);
        var mine = TestDb.AddCall(db, r, me, CallResponseStatus.Accepted);
        var theirs = TestDb.AddCall(db, r, other, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();
        var api = Calls(db, me);

        Assert.IsType<NoContentResult>((await api.GetMyPreScreening(mine.Id, Prep(db), default)).Result);
        Assert.Equal(404, StatusOf(await api.GetMyPreScreening(theirs.Id, Prep(db), default)));

        await api.SubmitPreScreening(mine.Id, Good(), Prep(db), default);
        var got = await api.GetMyPreScreening(mine.Id, Prep(db), default);
        Assert.Equal(200, StatusOf(got));
    }

    [Fact]
    public async Task Api_bao_gio_den_tra_dung_ma_loi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h);
        var mine = TestDb.AddCall(db, r, me, CallResponseStatus.Accepted);
        var done = TestDb.AddCall(db, TestDb.AddRequest(db, h), me, CallResponseStatus.Donated);
        await db.SaveChangesAsync();
        var api = Calls(db, me);

        Assert.Equal(400, StatusOf(await api.SetEta(mine.Id, new SetEtaRequestDto { Minutes = 0 }, Prep(db), default)));
        Assert.Equal(404, StatusOf(await api.SetEta(Guid.NewGuid(), new SetEtaRequestDto { Minutes = 15 }, Prep(db), default)));
        Assert.Equal(409, StatusOf(await api.SetEta(done.Id, new SetEtaRequestDto { Minutes = 15 }, Prep(db), default)));
        Assert.Equal(200, StatusOf(await api.SetEta(mine.Id, new SetEtaRequestDto { Minutes = 15 }, Prep(db), default)));
    }

    [Fact]
    public async Task Danh_sach_dang_den_co_gio_da_bao_va_moc_da_khai_phieu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var me = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h);
        var mine = TestDb.AddCall(db, r, me, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var api = Calls(db, me);
        await api.SetEta(mine.Id, new SetEtaRequestDto { Minutes = 20 }, Prep(db), default);
        await api.SubmitPreScreening(mine.Id, Good(), Prep(db), default);

        var result = await api.GetActive(default);
        var json = JsonSerializer.Deserialize<List<JsonElement>>(
            JsonSerializer.Serialize(((OkObjectResult)result.Result!).Value))!;
        var item = Assert.Single(json);
        Assert.Equal(JsonValueKind.String, item.GetProperty("EtaAt").ValueKind);
        Assert.Equal(JsonValueKind.String, item.GetProperty("PreScreeningSubmittedAt").ValueKind);
    }

    [Fact]
    public void Bo_cau_hoi_tra_200()
    {
        using var db = TestDb.Create();
        var me = TestDb.AddDonor(db);
        var res = Calls(db, me).GetPreScreeningForm();
        var form = Assert.IsType<PreScreeningFormDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
        Assert.Equal(PreScreeningForm.Questions.Count, form.Questions.Count);
        Assert.NotEmpty(form.ConsentText);
        Assert.Equal(5, form.OfficialCommitments.Count);
    }

    // ---------------------------------------------------------------
    // Man hinh quet QR
    // ---------------------------------------------------------------

    private static async Task<ArrivalLookupDto> Lookup(AppDbContext db, Hospital h, Donor d)
    {
        var controller = new DispatcherHomeController(db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = AsDispatcherOf(h) } }
        };
        var res = await controller.FindArrival(d.Id, null, default);
        return Assert.IsType<ArrivalLookupDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
    }

    [Fact]
    public async Task Quet_QR_thay_phieu_gio_den_va_lich_su_hien()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        d.LastDonationDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-120));
        db.Donations.Add(new Donation { Id = Guid.NewGuid(), DonorId = d.Id, HospitalId = h.Id, DonatedAt = DateTimeOffset.Now.AddDays(-120), VolumeMl = 350 });
        db.Donations.Add(new Donation { Id = Guid.NewGuid(), DonorId = d.Id, HospitalId = h.Id, DonatedAt = DateTimeOffset.Now.AddDays(-300), VolumeMl = 350 });
        var r = TestDb.AddRequest(db, h);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var flagged = PreScreeningFormTests.AllGood();
        flagged[PreScreeningForm.SymptomsId] = new() { "fever" };
        await Prep(db).SubmitPreScreeningAsync(c.Id, d.Id, new PreScreeningSubmitDto { Answers = flagged, Consent = true });
        await Prep(db).SetEtaAsync(c.Id, d.Id, 25);

        var dto = await Lookup(db, h, d);

        Assert.Equal(c.Id, dto.CallId);
        Assert.Equal(2, dto.DonationCount);
        Assert.Equal(d.LastDonationDate, dto.LastDonationDate);
        Assert.True(dto.EtaReportedByDonor);
        Assert.NotNull(dto.ExpectedArrivalAt);
        Assert.NotNull(dto.PreScreening);
        Assert.True(dto.PreScreening!.Flagged);
        Assert.Equal(3, dto.PreScreening.Lines.Count);
        var symptoms = dto.PreScreening.Lines.Single(l => l.Answer.Contains("Sốt"));
        Assert.True(symptoms.Concerning);
    }

    [Fact]
    public async Task Quet_QR_khi_chua_khai_phieu_va_chua_bao_gio_thi_uoc_tinh()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var d = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h);
        var c = TestDb.AddCall(db, r, d, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();

        var dto = await Lookup(db, h, d);

        Assert.Null(dto.PreScreening);
        Assert.False(dto.EtaReportedByDonor);
        Assert.Equal(c.RespondedAt!.Value.AddMinutes(c.TravelTimeMinutes), dto.ExpectedArrivalAt);
        Assert.Equal(0, dto.DonationCount);
        Assert.Null(dto.LastDonationDate);
    }

    // ---------------------------------------------------------------
    // Chi tiet yeu cau
    // ---------------------------------------------------------------

    [Fact]
    public async Task Chi_tiet_yeu_cau_co_gio_den_va_trang_thai_phieu_nhung_khong_lo_cau_tra_loi()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = TestDb.AddDonor(db);
        var b = TestDb.AddDonor(db, lngOffset: 0.006);
        var c3 = TestDb.AddDonor(db, lngOffset: 0.007);
        var r = TestDb.AddRequest(db, h, unitsNeeded: 3);
        var reported = TestDb.AddCall(db, r, a, CallResponseStatus.Accepted);
        var estimated = TestDb.AddCall(db, r, b, CallResponseStatus.Accepted);
        var declined = TestDb.AddCall(db, r, c3, CallResponseStatus.Declined);
        await db.SaveChangesAsync();

        var flagged = PreScreeningFormTests.AllGood();
        flagged[PreScreeningForm.FeelNowId] = new() { "unwell" };
        await Prep(db).SubmitPreScreeningAsync(reported.Id, a.Id, new PreScreeningSubmitDto { Answers = flagged, Consent = true });
        await Prep(db).SubmitPreScreeningAsync(estimated.Id, b.Id, Good());
        var eta = await Prep(db).SetEtaAsync(reported.Id, a.Id, 40);

        var controller = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier()))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = AsDispatcherOf(h) } }
        };
        var res = await controller.GetDetail(r.Id, default);
        var detail = Assert.IsType<RequestDetailDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
        var calls = detail.Rounds.SelectMany(x => x.Calls).ToDictionary(x => x.Id);

        Assert.Equal(eta.EtaAt, calls[reported.Id].ExpectedArrivalAt);
        Assert.True(calls[reported.Id].EtaReportedByDonor);
        Assert.Equal("Flagged", calls[reported.Id].PreScreeningStatus);

        Assert.False(calls[estimated.Id].EtaReportedByDonor);
        Assert.Equal(estimated.RespondedAt!.Value.AddMinutes(estimated.TravelTimeMinutes),
                     calls[estimated.Id].ExpectedArrivalAt);
        Assert.Equal("Submitted", calls[estimated.Id].PreScreeningStatus);

        Assert.Null(calls[declined.Id].ExpectedArrivalAt);
        Assert.Null(calls[declined.Id].PreScreeningStatus);

        // Chi tiet suc khoe chi o man hinh QR, khong o chi tiet yeu cau
        var json = JsonSerializer.Serialize(detail);
        Assert.DoesNotContain("Không khỏe", json);
        Assert.DoesNotContain("unwell", json);
    }

    [Fact]
    public async Task Loi_goi_da_ket_thuc_khong_con_hien_gio_den_va_phieu()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var a = TestDb.AddDonor(db);
        var r = TestDb.AddRequest(db, h);
        var call = TestDb.AddCall(db, r, a, CallResponseStatus.Accepted);
        await db.SaveChangesAsync();
        await Prep(db).SubmitPreScreeningAsync(call.Id, a.Id, Good());
        await Prep(db).SetEtaAsync(call.Id, a.Id, 10);

        call.ResponseStatus = CallResponseStatus.Donated;
        await db.SaveChangesAsync();

        var controller = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier()))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = AsDispatcherOf(h) } }
        };
        var res = await controller.GetDetail(r.Id, default);
        var detail = Assert.IsType<RequestDetailDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
        var dto = detail.Rounds.SelectMany(x => x.Calls).Single();

        Assert.Null(dto.ExpectedArrivalAt);
        Assert.False(dto.EtaReportedByDonor);
        Assert.Null(dto.PreScreeningStatus);
    }

    // ---------------------------------------------------------------
    // Don phieu cu
    // ---------------------------------------------------------------

    private static PreScreening Sheet(Call c, DateTimeOffset at) => new()
    {
        CallId = c.Id,
        FormVersion = PreScreeningForm.Version,
        AnswersJson = PreScreeningForm.ToJson(PreScreeningFormTests.AllGood()),
        ConsentedAt = at,
        SubmittedAt = at
    };

    [Fact]
    public async Task Xoa_phieu_cua_loi_goi_da_ket_thuc_qua_24_gio_va_giu_phan_con_lai()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        var now = DateTimeOffset.Now;

        var oldDone = TestDb.AddCall(db, r, TestDb.AddDonor(db), CallResponseStatus.Donated);
        var oldLive = TestDb.AddCall(db, r, TestDb.AddDonor(db, lngOffset: 0.006), CallResponseStatus.Accepted);
        var newDone = TestDb.AddCall(db, r, TestDb.AddDonor(db, lngOffset: 0.007), CallResponseStatus.CancelledByDonor);
        db.PreScreenings.Add(Sheet(oldDone, now.AddHours(-25)));
        db.PreScreenings.Add(Sheet(oldLive, now.AddHours(-30)));
        db.PreScreenings.Add(Sheet(newDone, now.AddHours(-2)));
        await db.SaveChangesAsync();

        int purged = await CallHousekeeping.PurgePreScreeningsAsync(db, now);

        Assert.Equal(1, purged);
        var left = await db.PreScreenings.AsNoTracking().Select(p => p.CallId).ToListAsync();
        Assert.DoesNotContain(oldDone.Id, left);
        Assert.Contains(oldLive.Id, left);   // van dang den: giu
        Assert.Contains(newDone.Id, left);   // moi ket thuc: giu de doi chieu trong ca
        // Loi goi van con, chi mat phieu
        Assert.Equal(3, await db.Calls.CountAsync());
    }

    [Fact]
    public async Task Moi_lan_quet_xoa_toi_da_mot_lo()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        var r = TestDb.AddRequest(db, h);
        var now = DateTimeOffset.Now;
        int total = CallHousekeeping.PurgeBatchSize + 3;
        for (int i = 0; i < total; i++)
        {
            var c = TestDb.AddCall(db, r, TestDb.AddDonor(db, lngOffset: 0.001 * i), CallResponseStatus.Expired);
            db.PreScreenings.Add(Sheet(c, now.AddDays(-2)));
        }
        await db.SaveChangesAsync();

        Assert.Equal(CallHousekeeping.PurgeBatchSize, await CallHousekeeping.PurgePreScreeningsAsync(db, now));
        Assert.Equal(3, await CallHousekeeping.PurgePreScreeningsAsync(db, now));
        Assert.Equal(0, await CallHousekeeping.PurgePreScreeningsAsync(db, now));
    }
}
