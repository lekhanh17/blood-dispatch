using BloodDispatch.Api.Services;

namespace BloodDispatch.Tests.Calls;

public class CallCancelReasonsTests
{
    [Theory]
    [InlineData("Busy")]
    [InlineData("traffic")]
    [InlineData("  UNWELL ")]
    [InlineData("Other")]
    public void IsValid_ma_trong_danh_sach_khong_phan_biet_hoa_thuong(string code)
        => Assert.True(CallCancelReasons.IsValid(code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Sick")]
    [InlineData("Busy; DROP TABLE Calls")]
    public void IsValid_tu_choi_ma_la_va_rong(string? code)
        => Assert.False(CallCancelReasons.IsValid(code));

    [Theory]
    [InlineData("busy", "Busy")]
    [InlineData(" TRAFFIC ", "Traffic")]
    public void Normalize_dua_ve_dang_chuan_de_thong_ke_khong_bi_tach(string input, string expected)
        => Assert.Equal(expected, CallCancelReasons.Normalize(input));

    [Fact]
    public void Describe_tra_chu_tieng_Viet_va_giu_nguyen_ma_la()
    {
        Assert.Equal("Kẹt việc đột xuất", CallCancelReasons.Describe("Busy"));
        Assert.Null(CallCancelReasons.Describe(null));
        Assert.Equal("MaCu", CallCancelReasons.Describe("MaCu"));
    }

    [Fact]
    public void Moi_ma_vua_cot_CancelReason_20_ky_tu_va_khong_trung()
    {
        Assert.All(CallCancelReasons.All, r => Assert.InRange(r.Code.Length, 1, 20));
        Assert.Equal(CallCancelReasons.All.Count,
            CallCancelReasons.All.Select(r => r.Code.ToUpperInvariant()).Distinct().Count());
    }
}
