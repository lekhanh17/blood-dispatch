using System.Text.Json;
using BloodDispatch.Api.Dtos;

namespace BloodDispatch.Tests.Calls;

// =====================================================================
// Hop dong JSON giua may chu va ung dung Flutter cho muc 6.2.
// ASP.NET Core dung JsonSerializerDefaults.Web (ten truong camelCase);
// ung dung doc dung cac khoa ben duoi. Doi ten thuoc tinh C# ma quen sua
// Dart thi test nay do truoc khi len may that.
// =====================================================================

public class JsonContractTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static JsonElement ToJson(object o) =>
        JsonSerializer.SerializeToElement(o, o.GetType(), Web);

    [Fact]
    public void Chi_tiet_yeu_cau_co_cac_khoa_ma_ung_dung_doc()
    {
        var json = ToJson(new RequestDetailDto { CancelledCount = 2, HealthDeferredCount = 1 });
        Assert.Equal(2, json.GetProperty("cancelledCount").GetInt32());
        Assert.Equal(1, json.GetProperty("healthDeferredCount").GetInt32());
    }

    [Fact]
    public void Loi_goi_trong_chi_tiet_co_ly_do_va_luc_huy()
    {
        var at = DateTimeOffset.Now;
        var json = ToJson(new CallDto { CancelReasonText = "Kẹt việc đột xuất", CancelledAt = at });
        Assert.Equal("Kẹt việc đột xuất", json.GetProperty("cancelReasonText").GetString());
        Assert.Equal(at, json.GetProperty("cancelledAt").GetDateTimeOffset());
    }

    [Fact]
    public void Muc_can_xu_ly_ngay_co_so_nguoi_vua_huy()
    {
        var json = ToJson(new ActionItemDto { RecentCancellations = 3 });
        Assert.Equal(3, json.GetProperty("recentCancellations").GetInt32());
    }

    [Fact]
    public void Ly_do_huy_co_code_va_text()
    {
        var json = ToJson(new CancelReasonDto { Code = "Busy", Text = "Kẹt việc đột xuất" });
        Assert.Equal("Busy", json.GetProperty("code").GetString());
        Assert.Equal("Kẹt việc đột xuất", json.GetProperty("text").GetString());
    }

    [Fact]
    public void Than_yeu_cau_huy_doc_duoc_khoa_reason_cua_ung_dung()
    {
        var dto = JsonSerializer.Deserialize<CancelCallRequestDto>("{\"reason\":\"Traffic\"}", Web);
        Assert.Equal("Traffic", dto!.Reason);
    }
}
