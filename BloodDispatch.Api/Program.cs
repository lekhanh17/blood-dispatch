using System.Text;
using System.Text.Json.Serialization;
using BloodDispatch.Api.Services;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

// ---------------------------------------------------------------------
// PHAN 1 - DANG KY DICH VU
// Moi thu can bom vao controller deu phai khai bao o day, TRUOC Build().
// ---------------------------------------------------------------------
var builder = WebApplication.CreateBuilder(args);

// --- Co so du lieu ---
// UseNetTopologySuite BAT BUOC phai co - thieu no thi moi truy van
// Location.Distance(...) deu loi khi chay.
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        x => x.UseNetTopologySuite()));

// --- Identity o che do CHI JWT ---
// Dung AddIdentityCore chu khong phai AddIdentity: ban day du se keo theo
// ca cookie va SignInManager, nhung day la backend cho ung dung di dong
// nen khong can cookie. Kiem mat khau bang UserManager.CheckPasswordAsync.
builder.Services
    .AddIdentityCore<ApplicationUser>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.User.RequireUniqueEmail = true;

        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

// --- Xac thuc bang JWT ---
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Thieu Jwt:Key trong appsettings.json");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],

            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),

            ValidateLifetime = true,
            // Mac dinh .NET cho phep lech 5 phut. Access token chi song 15 phut
            // nen 5 phut la qua nhieu - siet ve 30 giay.
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization();

// --- Dich vu cua do an ---
// Bo giai CP-SAT khong giu trang thai nen dung Singleton duoc.
//
// Xac suat phan hoi: co file mo hinh (Prediction:ModelPath, tinh tu thu
// muc project API) thi dung mo hinh hoc may, khong co thi dung cong thuc
// tay nhu truoc. MlProbabilityEstimator tu khoa khi nhieu yeu cau goi cung luc.
var modelSetting = builder.Configuration["Prediction:ModelPath"];
var modelFullPath = string.IsNullOrWhiteSpace(modelSetting)
    ? null
    : Path.Combine(builder.Environment.ContentRootPath, modelSetting);
bool mlEnabled = modelFullPath is not null && File.Exists(modelFullPath);

builder.Services.AddSingleton(_ => mlEnabled
    ? new DispatchSolver(new MlProbabilityEstimator(modelFullPath!, "FastTree"))
    : new DispatchSolver());

// Hieu chinh alpha va trong so do quy hiem - CHI ap dung khi dung hoc may.
// Xac suat hoc may trung thuc (cong thuc tay thoi phong ~2,2 lan) nen giu
// nguyen alpha se lam bo giai goi qua nhieu nguoi. Gia tri mac dinh 0,5 va 3
// chot tu mo phong; doi trong appsettings.json neu can thu nghiem.
var tuning = mlEnabled
    ? new SolverTuning(
        builder.Configuration.GetValue("Prediction:AlphaScale", SolverTuning.MachineLearning.AlphaScale),
        builder.Configuration.GetValue("Prediction:RarityWeight", SolverTuning.MachineLearning.RarityWeight!.Value))
    : SolverTuning.Default;

// Rang buoc C5a (toi da 3 loi goi / 30 ngay): mac dinh BAT.
// Dat Dispatch:EnforceCallLimit = false trong appsettings.json de tat khi demo.
//
// Nguoi hien chi dinh bat buoc goi (chi dung khi demo):
// Dispatch:PinnedDonorIds = [ "<Id trong bang Donors>" ]
var pinnedDonorIds = builder.Configuration
    .GetSection("Dispatch:PinnedDonorIds")
    .Get<Guid[]>() ?? Array.Empty<Guid>();

// Muc 6.9 - kha nang dat kham q_i trong rang buoc C6 (p_i * q_i >= alpha * n).
// Mac dinh TAT. Hai ti le la gia dinh, can hieu chinh khi co du lieu that.
ScreeningPassModel? screeningPass = builder.Configuration.GetValue("Dispatch:ScreeningPass:Enabled", false)
    ? new ScreeningPassModel(
        builder.Configuration.GetValue("Dispatch:ScreeningPass:FirstTimeRate", 0.8),
        builder.Configuration.GetValue("Dispatch:ScreeningPass:RepeatRate", 0.9))
    : null;

// Tinh nang B - do tin cay nhom mau g_i: nguoi chua duoc benh vien xet nghiem
// xac minh tinh ky vong nhan UnverifiedRate (gia dinh 0,9 - xem GroupConfidenceModel).
GroupConfidenceModel? groupConfidence = builder.Configuration.GetValue("Dispatch:GroupVerification:Enabled", false)
    ? new GroupConfidenceModel(
        builder.Configuration.GetValue("Dispatch:GroupVerification:UnverifiedRate", 0.9))
    : null;

tuning = tuning with
{
    EnforceCallLimit = builder.Configuration.GetValue("Dispatch:EnforceCallLimit", true),
    PinnedDonorIds = pinnedDonorIds.ToHashSet(),
    ScreeningPass = screeningPass,
    GroupConfidence = groupConfidence
};
builder.Services.AddSingleton(tuning);

// Hai dich vu duoi co dung AppDbContext nen phai Scoped theo vong doi request.
builder.Services.AddScoped<DispatchService>();
builder.Services.AddScoped<ArrivalPrepService>();
builder.Services.AddScoped<BloodTestService>();
builder.Services.AddScoped<OfferService>();
// Tinh nang D: ma QR ky so (khoa suy tu Jwt:Key neu khong co Qr:SigningKey).
builder.Services.AddSingleton<QrTokenService>();
builder.Services.AddScoped<CheckInService>();
builder.Services.AddScoped<TokenService>();

// --- Thong bao day ---
// Doc duong dan file khoa Firebase tu appsettings.json (Firebase:CredentialPath).
// File khoa nam NGOAI repo va khong bao gio duoc commit: no la khoa quan tri
// toan quyen cua project Firebase.
//   - Co file  -> gui thong bao that qua FCM
//   - Khong co -> chi ghi log (may khac clone repo ve van chay duoc)
var firebaseKeyPath = builder.Configuration["Firebase:CredentialPath"];
bool pushEnabled = !string.IsNullOrWhiteSpace(firebaseKeyPath) && File.Exists(firebaseKeyPath);

if (pushEnabled)
{
    // FirebaseApp la mot doi tuong dung chung toan ung dung, chi tao mot lan.
    // Doc khoa qua CredentialFactory va CHI RO kieu ServiceAccountCredential:
    // cach cu GoogleCredential.FromFile chap nhan moi loai file khoa nen da
    // bi danh dau loi thoi vi ly do an toan.
    FirebaseApp.Create(new AppOptions
    {
        Credential = CredentialFactory
            .FromFile<ServiceAccountCredential>(firebaseKeyPath)
            .ToGoogleCredential()
    });
    builder.Services.AddScoped<INotificationSender, FirebaseNotificationSender>();
}
else
{
    builder.Services.AddScoped<INotificationSender, ConsoleNotificationSender>();
}

// --- Gui email (ma dat lai mat khau) ---
// Co Smtp:User va Smtp:Password -> gui that; khong co -> in ma ra log.
// Smtp:Password dat trong User Secrets, khong dat trong appsettings.json.
bool mailEnabled = !string.IsNullOrWhiteSpace(builder.Configuration["Smtp:User"])
                && !string.IsNullOrWhiteSpace(builder.Configuration["Smtp:Password"]);

if (mailEnabled)
    builder.Services.AddScoped<IMailSender, SmtpMailSender>();
else
    builder.Services.AddScoped<IMailSender, ConsoleMailSender>();

// May khach HTTP de backend tai anh nen ban do thay cho ung dung.
// OpenStreetMap yeu cau User-Agent ghi ro ung dung nao dang goi,
// thieu thi bi tu choi voi ma 403.
builder.Services.AddHttpClient("osm", c =>
{
    c.BaseAddress = new Uri("https://tile.openstreetmap.org/");
    c.DefaultRequestHeaders.UserAgent.ParseAdd("BloodDispatch/1.0 (do an sinh vien)");
    c.Timeout = TimeSpan.FromSeconds(10);
});

// May khach HTTP goi may chu dinh tuyen OSRM (RoutesController).
// CHI dung de ve duong di tren ban do cho nguoi dung xem. Bo giai dung
// may khach rieng "osrm-table" ben duoi (muc 6.6), bo mo phong van tinh
// bang duong chim bay.
// May chu OSRM cong khai chi danh cho thu nghiem va co gioi han luot goi,
// nen RoutesController luu dem ket qua 24 gio.
builder.Services.AddHttpClient("osrm", c =>
{
    c.BaseAddress = new Uri("https://router.project-osrm.org/");
    c.DefaultRequestHeaders.UserAgent.ParseAdd("BloodDispatch/1.0 (do an sinh vien)");
    c.Timeout = TimeSpan.FromSeconds(10);
});

// Muc 6.6: thoi gian di chuyen theo duong that cho bo giai - goi Table API
// cua OSRM TU HOST (xem tools/osrm/README.md). Tat mac dinh: van dung
// duong chim bay nhu cu. Khong dung may chu cong khai o tren cho viec nay:
// moi lan dieu phoi hoi ca tram diem, may chu cong khai se chan.
builder.Services.Configure<RoutingOptions>(builder.Configuration.GetSection(RoutingOptions.Section));

// Lien he truc tiep nguoi hien (goi / SMS / Zalo): loi goi chua tra loi
// phai cho bay nhieu phut moi duoc lien he.
builder.Services.Configure<DirectContactOptions>(builder.Configuration.GetSection(DirectContactOptions.Section));
var routing = builder.Configuration.GetSection(RoutingOptions.Section).Get<RoutingOptions>() ?? new RoutingOptions();
if (routing.Enabled && !Uri.TryCreate(routing.BaseUrl, UriKind.Absolute, out _))
    throw new InvalidOperationException(
        $"{RoutingOptions.Section}:BaseUrl khong hop le: '{routing.BaseUrl}'. Vi du: http://localhost:5050/");
builder.Services.AddHttpClient(OsrmTravelTimeProvider.HttpClientName,
    c => OsrmTravelTimeProvider.ConfigureClient(c, routing));
builder.Services.AddSingleton<ITravelTimeProvider, OsrmTravelTimeProvider>();

// Tac vu nen: mot phut mot lan, chuyen yeu cau qua han sang Failed va
// loi goi het thoi han phan hoi sang Expired.
builder.Services.AddHostedService<ExpiryCleanupService>();

builder.Services.AddControllers(o => o.Filters.Add(new WriteConflictFilter()))
    .AddJsonOptions(o =>
    {
        // Tra enum duoi dang chuoi ("A", "Positive") thay vi so (1, 1).
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// --- Swagger co o nhap token ---
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "BloodDispatch API",
        Version = "v1",
        Description = "He thong ho tro ra quyet dinh dieu phoi nguoi hien mau khan cap"
    });

    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Dan access token vao day, KHONG can go chu Bearer."
    });

    o.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// ---------------------------------------------------------------------
// PHAN 2 - DUNG UNG DUNG
// Sau dong nay khong dang ky dich vu duoc nua.
// ---------------------------------------------------------------------
var app = builder.Build();

// Bao ro luc khoi dong dang dung cach gui thong bao nao, de khoi phai
// doan khi dien thoai khong nhan duoc thong bao.
if (pushEnabled)
    app.Logger.LogInformation("Thong bao day: BAT (Firebase Cloud Messaging)");
else
    app.Logger.LogWarning(
        "Thong bao day: TAT - khong tim thay file khoa Firebase tai '{Path}'. Chi ghi log.",
        firebaseKeyPath ?? "(chua cau hinh Firebase:CredentialPath)");

if (mlEnabled)
    app.Logger.LogInformation(
        "Xac suat phan hoi: mo hinh hoc may ({Path}), he so alpha x{Alpha}, trong so quy hiem {Rarity}",
        modelFullPath, tuning.AlphaScale, tuning.EffectiveRarityWeight);
else
    app.Logger.LogWarning(
        "Xac suat phan hoi: cong thuc tay - khong thay file mo hinh '{Path}'",
        modelFullPath ?? "(chua cau hinh Prediction:ModelPath)");

if (tuning.EnforceCallLimit)
    app.Logger.LogInformation("Tran loi goi C5a: BAT (toi da 3 loi goi / 30 ngay)");
else
    app.Logger.LogWarning("Tran loi goi C5a: TAT (Dispatch:EnforceCallLimit = false) - chi dung khi demo");

if (tuning.PinnedDonorIds is { Count: > 0 } pinnedSet)
    app.Logger.LogWarning(
        "Nguoi hien chi dinh bat buoc goi: {Ids} - chi dung khi demo",
        string.Join(", ", pinnedSet));

if (mailEnabled)
    app.Logger.LogInformation("Gui email: BAT (SMTP {Host})", builder.Configuration["Smtp:Host"] ?? "smtp.gmail.com");
else
    app.Logger.LogWarning("Gui email: TAT - chua cau hinh Smtp:User / Smtp:Password. Ma xac nhan se in ra log.");

// Tao ba vai tro neu chua co. Chay mot lan moi khi khoi dong.
await SeedRolesAsync(app.Services);

// Tao san thu muc chua anh dai dien de lan tai len dau tien khong loi.
EnsureAvatarFolder(app.Environment);

// ---------------------------------------------------------------------
// PHAN 3 - DUONG ONG XU LY REQUEST
// Thu tu cac dong o day co y nghia, khong duoc dao lung tung.
// ---------------------------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Chi chuyen huong sang HTTPS o moi truong that.
// Khi phat trien, thiet bi gia lap Android goi vao http://10.0.2.2:<cong>
// va KHONG tin chung chi tu ky cua localhost, nen bat chuyen huong o day
// se lam moi loi goi tu dien thoai that bai voi ma 307.
if (!app.Environment.IsDevelopment())
    app.UseHttpsRedirection();

// Tra ve tep tinh trong wwwroot - anh dai dien nam o day.
// Phai dat TRUOC UseAuthentication: anh dai dien duoc xem tu do, neu bat
// nguoc lai thi the <Image> trong ung dung se khong kem duoc token.
app.UseStaticFiles();

// UseAuthentication PHAI nam tren UseAuthorization:
// xac dinh ban la ai truoc, roi moi xet ban duoc lam gi.
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();


// ---------------------------------------------------------------------
static async Task SeedRolesAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

    foreach (var name in new[] { "Donor", "Dispatcher", "Admin" })
        if (!await roles.RoleExistsAsync(name))
            await roles.CreateAsync(new IdentityRole<Guid>(name));
}

static void EnsureAvatarFolder(IWebHostEnvironment env)
{
    var webRoot = string.IsNullOrEmpty(env.WebRootPath)
        ? Path.Combine(env.ContentRootPath, "wwwroot")
        : env.WebRootPath;

    Directory.CreateDirectory(Path.Combine(webRoot, "avatars"));
}