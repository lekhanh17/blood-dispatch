using System.Text.Json;
using System.Text.Json.Serialization;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;

namespace BloodDispatch.Tests.Arrival;

// =====================================================================
// Hop dong JSON muc 6.9 giua may chu va ung dung Flutter. Dung dung cau
// hinh cua Program.cs: JsonSerializerDefaults.Web + enum dang chuoi. Khoa
// trong tu dien cau tra loi ("feel-now") phai giu nguyen, khong bi doi
// sang camelCase - Dart doc dung chuoi do.
// =====================================================================

public class ArrivalJsonContractTests
{
    private static readonly JsonSerializerOptions Web = CreateWeb();

    private static JsonSerializerOptions CreateWeb()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }

    private static JsonElement ToJson(object o) => JsonSerializer.SerializeToElement(o, o.GetType(), Web);

    [Fact]
    public void Bo_cau_hoi_co_cac_khoa_ung_dung_doc()
    {
        var json = ToJson(ArrivalPrepService.GetForm());

        Assert.Equal(PreScreeningForm.Version, json.GetProperty("version").GetString());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("consentText").GetString()));
        Assert.Equal(5, json.GetProperty("officialCommitments").GetArrayLength());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("source").GetString()));

        var questions = json.GetProperty("questions").EnumerateArray().ToList();
        var symptoms = questions.Single(q => q.GetProperty("id").GetString() == PreScreeningForm.SymptomsId);
        Assert.Equal("Multiple", symptoms.GetProperty("kind").GetString());
        Assert.Equal("Single", questions[0].GetProperty("kind").GetString());

        var none = symptoms.GetProperty("options").EnumerateArray()
            .Single(o => o.GetProperty("code").GetString() == "none");
        Assert.True(none.GetProperty("exclusive").GetBoolean());
        Assert.False(string.IsNullOrEmpty(none.GetProperty("text").GetString()));
    }

    [Fact]
    public void Phieu_gui_len_doc_duoc_khoa_co_gach_noi()
    {
        const string body = "{\"answers\":{\"feel-now\":[\"good\"],\"heavy-24h\":[\"no\"],\"symptoms\":[\"none\"]},\"consent\":true}";

        var dto = JsonSerializer.Deserialize<PreScreeningSubmitDto>(body, Web)!;

        Assert.True(dto.Consent);
        Assert.Null(PreScreeningForm.Validate(dto.Answers));
        Assert.Equal(new List<string> { "good" }, dto.Answers!["feel-now"]);
    }

    [Fact]
    public void Phieu_cua_minh_giu_nguyen_khoa_cau_hoi()
    {
        var json = ToJson(new MyPreScreeningDto
        {
            FormVersion = "pl2-v1",
            Answers = new() { ["feel-now"] = new() { "tired" } },
            SubmittedAt = DateTimeOffset.Now
        });

        Assert.Equal("tired", json.GetProperty("answers").GetProperty("feel-now")[0].GetString());
        Assert.Equal("pl2-v1", json.GetProperty("formVersion").GetString());
        Assert.Equal(JsonValueKind.String, json.GetProperty("submittedAt").ValueKind);
    }

    [Fact]
    public void Ket_qua_gui_phieu_va_bao_gio_den()
    {
        var r = ToJson(new PreScreeningResultDto { Flagged = true, Message = "x", SubmittedAt = DateTimeOffset.Now });
        Assert.True(r.GetProperty("flagged").GetBoolean());
        Assert.Equal("x", r.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.String, r.GetProperty("submittedAt").ValueKind);

        var e = ToJson(new EtaResultDto { EtaAt = DateTimeOffset.Now, AfterDeadline = true });
        Assert.True(e.GetProperty("afterDeadline").GetBoolean());
        Assert.Equal(JsonValueKind.String, e.GetProperty("etaAt").ValueKind);

        var req = JsonSerializer.Deserialize<SetEtaRequestDto>("{\"minutes\":30}", Web)!;
        Assert.Equal(30, req.Minutes);
    }

    [Fact]
    public void Man_hinh_quet_QR_co_cac_khoa_moi()
    {
        var json = ToJson(new ArrivalLookupDto
        {
            ExpectedArrivalAt = DateTimeOffset.Now,
            EtaReportedByDonor = true,
            DonationCount = 4,
            LastDonationDate = new DateOnly(2026, 8, 1),
            PreScreening = new PreScreeningStaffViewDto
            {
                SubmittedAt = DateTimeOffset.Now,
                Flagged = true,
                Lines = new() { new PreScreeningLineDto { Question = "q", Answer = "a", Concerning = true } }
            }
        });

        Assert.Equal(JsonValueKind.String, json.GetProperty("expectedArrivalAt").ValueKind);
        Assert.True(json.GetProperty("etaReportedByDonor").GetBoolean());
        Assert.Equal(4, json.GetProperty("donationCount").GetInt32());
        Assert.Equal("2026-08-01", json.GetProperty("lastDonationDate").GetString());

        var pre = json.GetProperty("preScreening");
        Assert.True(pre.GetProperty("flagged").GetBoolean());
        var line = pre.GetProperty("lines")[0];
        Assert.Equal("q", line.GetProperty("question").GetString());
        Assert.Equal("a", line.GetProperty("answer").GetString());
        Assert.True(line.GetProperty("concerning").GetBoolean());
    }

    [Fact]
    public void Loi_goi_trong_chi_tiet_co_gio_den_va_trang_thai_phieu()
    {
        var json = ToJson(new CallDto
        {
            ExpectedArrivalAt = DateTimeOffset.Now,
            EtaReportedByDonor = true,
            PreScreeningStatus = "Flagged"
        });

        Assert.Equal(JsonValueKind.String, json.GetProperty("expectedArrivalAt").ValueKind);
        Assert.True(json.GetProperty("etaReportedByDonor").GetBoolean());
        Assert.Equal("Flagged", json.GetProperty("preScreeningStatus").GetString());
    }
}
