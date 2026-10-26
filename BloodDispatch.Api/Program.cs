using System.Text.Json.Serialization;
using BloodDispatch.Api.Services;
using BloodDispatch.Infrastructure.Data;
using BloodDispatch.Optimization;
using Microsoft.EntityFrameworkCore;

// ---------------------------------------------------------------------
// PHAN 1 - DANG KY DICH VU
// Moi thu can bom vao controller deu phai khai bao o day, TRUOC Build().
// ---------------------------------------------------------------------
var builder = WebApplication.CreateBuilder(args);

// Ket noi co so du lieu.
// UseNetTopologySuite BAT BUOC phai co - thieu no thi moi truy van
// Location.Distance(...) deu loi khi chay.
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        x => x.UseNetTopologySuite()));

// Bo giai CP-SAT khong giu trang thai nen dung Singleton duoc,
// tiet kiem chi phi khoi tao cho moi lan goi.
builder.Services.AddSingleton<DispatchSolver>();

// Dich vu dieu phoi co dung AppDbContext nen phai Scoped theo vong doi request.
builder.Services.AddScoped<DispatchService>();

// Tuan nay chi ghi log. Tuan sau doi dong duoi thanh
// builder.Services.AddScoped<INotificationSender, FirebaseNotificationSender>();
builder.Services.AddScoped<INotificationSender, ConsoleNotificationSender>();

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        // Tra enum duoi dang chuoi ("A", "Positive") thay vi so (1, 1).
        // Doc JSON tren Swagger de hieu hon han.
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// ---------------------------------------------------------------------
// PHAN 2 - DUNG UNG DUNG
// Sau dong nay khong dang ky dich vu duoc nua.
// ---------------------------------------------------------------------
var app = builder.Build();

// ---------------------------------------------------------------------
// PHAN 3 - DUONG ONG XU LY REQUEST
// Thu tu cac dong o day co y nghia, khong duoc dao lung tung.
// ---------------------------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Chua bat xac thuc trong tuan nay - controller dang de [AllowAnonymous].
// Khi lam xong AuthController thi them app.UseAuthentication(); NGAY TREN dong duoi.
app.UseAuthorization();

app.MapControllers();

app.Run();