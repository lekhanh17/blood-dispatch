using System.Security.Claims;
using BloodDispatch.Api.Controllers;
using BloodDispatch.Api.Dtos;
using BloodDispatch.Api.Services;
using BloodDispatch.Domain.Entities;
using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BloodDispatch.Tests.Accounts;

public class ProfileRulesTests
{
    [Theory]
    [InlineData(10.76, 106.66, true)]
    [InlineData(8, 102, true)]
    [InlineData(24, 110, true)]
    [InlineData(7.9, 106, false)]
    [InlineData(106.66, 10.76, false)]              // dao kinh do va vi do
    [InlineData(double.NaN, 106.66, false)]         // NaN lot qua kieu so sanh "< 8 or > 24"
    [InlineData(10.76, double.NaN, false)]
    [InlineData(double.PositiveInfinity, 106.66, false)]
    public void Toa_do_trong_viet_nam(double lat, double lng, bool ok) =>
        Assert.Equal(ok, ProfileRules.InVietnam(lat, lng));

    [Fact]
    public void Nhom_mau_thieu_hoac_la_bi_chan()
    {
        foreach (var g in Enum.GetValues<BloodGroup>())
            foreach (var rh in Enum.GetValues<RhFactor>())
                Assert.Null(ProfileRules.BloodProblem(g, rh));

        Assert.NotNull(ProfileRules.BloodProblem(default, RhFactor.Positive));   // JSON thieu truong
        Assert.NotNull(ProfileRules.BloodProblem(BloodGroup.O, default));
        Assert.NotNull(ProfileRules.BloodProblem((BloodGroup)999, RhFactor.Positive));
    }

    [Fact]
    public void Ho_ten_va_dia_chi_vua_voi_cot_csdl()
    {
        Assert.Null(ProfileRules.NameProblem(new string('x', 150)));
        Assert.NotNull(ProfileRules.NameProblem(new string('x', 151)));
        Assert.NotNull(ProfileRules.NameProblem("   "));
        Assert.NotNull(ProfileRules.NameProblem(null));

        Assert.Equal(300, ProfileRules.CleanAddress(new string('y', 900)).Length);
        Assert.Equal("Quận 5", ProfileRules.CleanAddress("  Quận 5 "));
        Assert.Equal(string.Empty, ProfileRules.CleanAddress(null));

        // Hang so phai khop voi cot that trong mo hinh EF.
        using var db = TestDb.Create();
        int? Max(Type t, string p) => db.Model.FindEntityType(t)!.FindProperty(p)!.GetMaxLength();
        Assert.Equal(ProfileRules.MaxNameLength, Max(typeof(ApplicationUser), nameof(ApplicationUser.FullName)));
        Assert.Equal(ProfileRules.MaxAddressLength, Max(typeof(Donor), nameof(Donor.AddressText)));
    }
}

public class AuthSafetyTests
{
    private const string Password = "MatKhau2026";

    private sealed class NoMail : IMailSender
    {
        public Task SendAsync(string to, string subject, string html, CancellationToken ct = default) => Task.CompletedTask;
    }

    /// <summary>AuthController voi UserManager that, cau hinh khoa giong Program.cs.</summary>
    private static async Task<(AuthController Api, UserManager<ApplicationUser> Users)> Build(AppDbContext db)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton(db);
        services.AddIdentityCore<ApplicationUser>(o =>
            {
                o.Password.RequireNonAlphanumeric = false;
                o.User.RequireUniqueEmail = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();
        var sp = services.BuildServiceProvider();

        await sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>().CreateAsync(new IdentityRole<Guid>("Donor"));
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "khoa-chi-dung-khi-kiem-thu-dai-hon-32-ky-tu",
            ["Jwt:Issuer"] = "test",
            ["Jwt:Audience"] = "test"
        }).Build();
        return (new AuthController(db, users, new TokenService(cfg, users), new NoMail(),
            NullLogger<AuthController>.Instance), users);
    }

    private static RegisterDto Form(string email = "a@test.vn") => new()
    {
        Email = email, Password = Password, FullName = "  Nguyễn Văn A ", PhoneNumber = "0901234567",
        BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive, Gender = Gender.Male, WeightKg = 60,
        DateOfBirth = DateOnly.FromDateTime(DateTime.Today.AddYears(-30)),
        Latitude = 10.76, Longitude = 106.66, AddressText = "Quận 5"
    };

    [Fact]
    public async Task Dang_ky_du_lieu_sai_bi_chan_va_khong_luu_gi()
    {
        using var db = TestDb.Create();
        var (api, _) = await Build(db);

        foreach (var spoil in new Action<RegisterDto>[]
                 {
                     f => f.BloodGroup = default, f => f.BloodGroup = (BloodGroup)999, f => f.RhFactor = default,
                     f => f.Gender = default, f => f.FullName = "  ", f => f.FullName = new string('x', 151),
                     f => f.WeightKg = 100_000, f => f.Latitude = double.NaN
                 })
        {
            var form = Form();
            spoil(form);
            Assert.IsType<BadRequestObjectResult>((await api.Register(form, default)).Result);
        }
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.Donors.CountAsync());

        var good = Form();
        good.AddressText = new string('y', 900);
        Assert.IsType<OkObjectResult>((await api.Register(good, default)).Result);
        Assert.Equal(300, (await db.Donors.SingleAsync()).AddressText.Length);
        Assert.Equal("Nguyễn Văn A", (await db.Users.SingleAsync()).FullName);
    }

    [Fact]
    public async Task Sai_mat_khau_5_lan_thi_khoa_ca_khi_nhap_dung()
    {
        using var db = TestDb.Create();
        var (api, users) = await Build(db);
        await api.Register(Form(), default);
        async Task<IActionResult?> Login(string pw) =>
            (await api.Login(new LoginDto { Email = "a@test.vn", Password = pw }, default)).Result;

        for (int i = 0; i < 4; i++) Assert.IsType<UnauthorizedObjectResult>(await Login("sai"));
        Assert.IsType<OkObjectResult>(await Login(Password));   // chua toi 5 lan: vao duoc, dem lai tu dau
        Assert.Equal(0, (await db.Users.SingleAsync()).AccessFailedCount);

        for (int i = 0; i < 5; i++) Assert.IsType<UnauthorizedObjectResult>(await Login("sai"));
        var locked = Assert.IsType<UnauthorizedObjectResult>(await Login(Password));
        Assert.Contains("15 phút", locked.Value!.ToString());

        // Het 15 phut thi vao lai binh thuong.
        await users.SetLockoutEndDateAsync(await db.Users.SingleAsync(), DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.IsType<OkObjectResult>(await Login(Password));
    }

    [Fact]
    public async Task Tao_yeu_cau_sai_nhom_mau_uu_tien_hoac_han_qua_xa_bi_chan()
    {
        using var db = TestDb.Create();
        var h = TestDb.AddHospital(db);
        await db.SaveChangesAsync();
        var api = new RequestsController(db, Services.Dispatch(db, new RecordingNotifier()))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        new[] { new Claim(ClaimTypes.Role, "Admin") }, "test"))
                }
            }
        };
        CreateRequestDto Req() => new()
        {
            HospitalId = h.Id, BloodGroup = BloodGroup.O, RhFactor = RhFactor.Positive, UnitsNeeded = 1,
            Component = BloodComponent.WholeBlood, Priority = RequestPriority.Critical,
            Deadline = DateTimeOffset.Now.AddHours(4)
        };

        foreach (var spoil in new Action<CreateRequestDto>[]
                 {
                     r => r.BloodGroup = default, r => r.RhFactor = (RhFactor)99, r => r.Priority = default,
                     r => r.Deadline = DateTimeOffset.Now.AddDays(31)
                 })
        {
            var dto = Req();
            spoil(dto);
            Assert.IsType<BadRequestObjectResult>((await api.Create(dto, default)).Result);
        }
        Assert.Equal(0, await db.BloodRequests.CountAsync());
        Assert.IsType<CreatedAtActionResult>((await api.Create(Req(), default)).Result);

        // Quan tri vien mo yeu cau khong ton tai: 404, khong phai 500.
        Assert.IsType<NotFoundObjectResult>((await api.GetDetail(Guid.NewGuid(), default)).Result);
    }
}
