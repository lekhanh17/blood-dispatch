using System.Text.Json;
using BloodDispatch.Api.Services;

namespace BloodDispatch.Tests.Arrival;

// =====================================================================
// Muc 6.9 - bo cau hoi phieu khai truoc: kiem tra dau vao, danh dau
// "can luu y", luu / doc lai, hien cho nhan vien.
// =====================================================================

public class PreScreeningFormTests
{
    /// <summary>Phieu hop le, moi cau deu binh thuong.</summary>
    internal static Dictionary<string, List<string>> AllGood() => new()
    {
        [PreScreeningForm.FeelNowId] = new() { "good" },
        [PreScreeningForm.HeavyActivityId] = new() { "no" },
        [PreScreeningForm.SymptomsId] = new() { "none" }
    };

    [Fact]
    public void Phieu_binh_thuong_hop_le_va_khong_can_luu_y()
    {
        var a = AllGood();
        Assert.Null(PreScreeningForm.Validate(a));
        Assert.False(PreScreeningForm.IsFlagged(a));
    }

    [Fact]
    public void Phieu_rong_hoac_null_bi_tu_choi()
    {
        Assert.NotNull(PreScreeningForm.Validate(null));
        Assert.NotNull(PreScreeningForm.Validate(new Dictionary<string, List<string>>()));
    }

    [Theory]
    [InlineData(PreScreeningForm.FeelNowId)]
    [InlineData(PreScreeningForm.HeavyActivityId)]
    [InlineData(PreScreeningForm.SymptomsId)]
    public void Thieu_bat_ky_cau_nao_bi_tu_choi(string missing)
    {
        var a = AllGood();
        a.Remove(missing);
        Assert.NotNull(PreScreeningForm.Validate(a));
    }

    [Fact]
    public void Cau_tra_loi_rong_bi_tu_choi_khong_coi_la_khong_co()
    {
        // "Bo qua" khong duoc hieu thanh "khong co bieu hien".
        var a = AllGood();
        a[PreScreeningForm.SymptomsId] = new();
        Assert.NotNull(PreScreeningForm.Validate(a));
    }

    [Fact]
    public void Cau_hoi_la_bi_tu_choi()
    {
        var a = AllGood();
        a["hiv-status"] = new() { "no" };
        Assert.NotNull(PreScreeningForm.Validate(a));
    }

    [Fact]
    public void Lua_chon_la_bi_tu_choi()
    {
        var a = AllGood();
        a[PreScreeningForm.FeelNowId] = new() { "great" };
        Assert.NotNull(PreScreeningForm.Validate(a));
    }

    [Fact]
    public void Cau_chon_mot_ma_chon_hai_bi_tu_choi()
    {
        var a = AllGood();
        a[PreScreeningForm.FeelNowId] = new() { "good", "tired" };
        Assert.NotNull(PreScreeningForm.Validate(a));
    }

    [Fact]
    public void Lua_chon_lap_bi_tu_choi()
    {
        var a = AllGood();
        a[PreScreeningForm.SymptomsId] = new() { "fever", "fever" };
        Assert.NotNull(PreScreeningForm.Validate(a));
    }

    [Fact]
    public void Khong_the_vua_khong_co_vua_co_bieu_hien()
    {
        var a = AllGood();
        a[PreScreeningForm.SymptomsId] = new() { "none", "fever" };
        Assert.NotNull(PreScreeningForm.Validate(a));
    }

    [Theory]
    [InlineData(PreScreeningForm.FeelNowId, "tired")]
    [InlineData(PreScreeningForm.FeelNowId, "unwell")]
    [InlineData(PreScreeningForm.HeavyActivityId, "yes")]
    [InlineData(PreScreeningForm.SymptomsId, "weight-loss")]
    [InlineData(PreScreeningForm.SymptomsId, "fever")]
    public void Moi_cau_tra_loi_dang_ngai_deu_danh_dau_can_luu_y(string question, string option)
    {
        var a = AllGood();
        a[question] = new() { option };
        Assert.Null(PreScreeningForm.Validate(a));
        Assert.True(PreScreeningForm.IsFlagged(a));
    }

    [Fact]
    public void Nhieu_bieu_hien_cung_luc_hop_le()
    {
        var a = AllGood();
        a[PreScreeningForm.SymptomsId] = new() { "night-sweats", "lymph" };
        Assert.Null(PreScreeningForm.Validate(a));
        Assert.True(PreScreeningForm.IsFlagged(a));
    }

    [Fact]
    public void Luu_roi_doc_lai_giu_nguyen_cau_tra_loi()
    {
        var a = AllGood();
        a[PreScreeningForm.SymptomsId] = new() { "fever", "digestive" };

        var back = PreScreeningForm.FromJson(PreScreeningForm.ToJson(a));

        Assert.Equal(a.Keys.OrderBy(k => k), back.Keys.OrderBy(k => k));
        foreach (var k in a.Keys) Assert.Equal(a[k], back[k]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("khong phai json")]
    [InlineData("[1,2,3]")]
    public void Du_lieu_hong_doc_ra_phieu_rong_khong_nem_loi(string? json)
    {
        Assert.Empty(PreScreeningForm.FromJson(json));
        Assert.Empty(PreScreeningForm.Describe(json));
    }

    [Fact]
    public void Nhan_vien_thay_chu_de_doc_va_dong_can_luu_y()
    {
        var a = AllGood();
        a[PreScreeningForm.FeelNowId] = new() { "tired" };

        var lines = PreScreeningForm.Describe(PreScreeningForm.ToJson(a));

        Assert.Equal(3, lines.Count);
        var feel = lines[0];
        Assert.Equal("Hơi mệt", feel.Answer);
        Assert.True(feel.Concerning);
        Assert.All(lines.Skip(1), l => Assert.False(l.Concerning));
        Assert.Equal("Không có biểu hiện nào ở trên", lines[2].Answer);
    }

    [Fact]
    public void Phieu_cu_co_ma_la_van_hien_ra_khong_bi_giau()
    {
        var lines = PreScreeningForm.Describe("{\"old-question\":[\"x\"]}");
        var line = Assert.Single(lines);
        Assert.Equal("old-question", line.Question);
        Assert.Equal("x", line.Answer);
    }

    [Fact]
    public void Bo_cau_hoi_gui_cho_ung_dung_khong_lo_dap_an_can_luu_y()
    {
        // Lo co "Concerning" thi nguoi hien de chon theo dap an "an toan".
        var json = JsonSerializer.Serialize(ArrivalPrepService.GetForm());
        Assert.DoesNotContain("oncerning", json);
        Assert.Contains("Exclusive", json);
    }

    [Fact]
    public void Moi_cau_nhieu_lua_chon_co_lua_chon_khong_co()
    {
        foreach (var q in PreScreeningForm.Questions.Where(q => q.Kind == PreScreeningKind.Multiple))
            Assert.Contains(q.Options, o => o.Exclusive && !o.Concerning);
    }

    [Fact]
    public void Ma_lua_chon_trong_moi_cau_khong_trung()
    {
        Assert.Equal(PreScreeningForm.Questions.Count,
            PreScreeningForm.Questions.Select(q => q.Id).Distinct().Count());
        foreach (var q in PreScreeningForm.Questions)
            Assert.Equal(q.Options.Count, q.Options.Select(o => o.Code).Distinct().Count());
    }

    [Fact]
    public void Phieu_toi_da_van_vua_cot_2000_ky_tu()
    {
        // Chon moi bieu hien (truong hop dai nhat) - phai vua cot AnswersJson.
        var a = AllGood();
        a[PreScreeningForm.SymptomsId] = PreScreeningForm.Questions
            .Single(q => q.Id == PreScreeningForm.SymptomsId)
            .Options.Where(o => !o.Exclusive).Select(o => o.Code).ToList();
        a[PreScreeningForm.FeelNowId] = new() { "unwell" };

        Assert.Null(PreScreeningForm.Validate(a));
        Assert.True(PreScreeningForm.ToJson(a).Length < 2000);
    }
}
