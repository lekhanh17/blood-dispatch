using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// TAC VU NEN DON DU LIEU HET HAN
//
// Chay mot phut mot lan, lam bon viec:
//   1. Yeu cau mau qua han chot ma van Open  -> chuyen sang Failed.
//   2. Loi goi qua thoi han phan hoi ma van Pending -> chuyen sang Expired.
//   3. Don loi goi "treo" cua yeu cau da dong (CallHousekeeping) de nguoi
//      hien khong bi chi muc UX_Calls_Donor_Live khoa mai mai.
//   4. Xoa phieu khai truoc cua loi goi da ket thuc qua 24 gio (muc 6.9).
//
// Vi sao can? Khong co no thi danh sach "yeu cau dang mo" cu day dan cac
// yeu cau chet tu nhieu ngay truoc, va bang Calls khong bao gio phan anh
// dung thuc te - loi goi khong ai tra loi se nam o trang thai cho mai mai.
//
// Vi sao la tac vu nen chu khong xu ly luc doc du lieu? Vi trang thai
// phai dung ngay ca khi khong ai mo ung dung. Bao cao thong ke, truy van
// SQL truc tiep, va cac dot goi sau deu doc tu bang - chung phai thay du
// lieu dung ma khong phu thuoc vao viec co nguoi dang xem hay khong.
// =====================================================================

public sealed class ExpiryCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpiryCleanupService> _logger;

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    public ExpiryCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpiryCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Tac vu don du lieu het han da khoi dong");

        using var timer = new PeriodicTimer(Interval);

        try
        {
            // Quet ngay mot lan luc khoi dong, khong doi het phut dau tien
            do
            {
                await SweepAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Ung dung dang tat - khong phai loi
        }
    }

    // -----------------------------------------------------------------
    private async Task SweepAsync(CancellationToken ct)
    {
        try
        {
            var now = DateTimeOffset.Now;

            // BackgroundService la Singleton, ma AppDbContext la Scoped.
            // Khong tiem thang DbContext vao day duoc - phai tu tao pham vi
            // cho moi lan quet, va giai phong ngay sau do.
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            // ExecuteUpdateAsync sinh ra mot cau UPDATE duy nhat chay thang
            // tren may chu, khong nap ban ghi ve bo nho. Voi tac vu quet
            // dinh ky thi day la cach re nhat.
            int expiredCalls = await db.Calls
                .Where(c => c.ResponseStatus == CallResponseStatus.Pending
                         && c.ExpiresAt < now)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(c => c.ResponseStatus,
                                       CallResponseStatus.Expired), ct);

            int failedRequests = await db.BloodRequests
                .Where(r => r.Status == RequestStatus.Open && r.Deadline < now)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(r => r.Status, RequestStatus.Failed)
                          .SetProperty(r => r.ClosedAt, now), ct);

            // Chay SAU khi danh dau yeu cau qua han: loi goi cua yeu cau vua
            // chuyen Failed duoc don ngay trong cung lan quet.
            var housekeeping = await CallHousekeeping.SweepAsync(db, now, ct);

            // Chay SAU SweepAsync: loi goi vua bi dong o tren cung duoc tinh.
            int purged = await CallHousekeeping.PurgePreScreeningsAsync(db, now, ct);

            // Tinh nang C: dang ky hien qua khung gio ma chua xu ly.
            int offers = await OfferService.ExpireStaleAsync(db, now, ct);

            if (expiredCalls > 0 || failedRequests > 0
                || housekeeping.ExpiredPending > 0 || housekeeping.ClosedAccepted > 0 || purged > 0 || offers > 0)
                _logger.LogInformation(
                    "Da don: {Calls} loi goi het han, {Requests} yeu cau qua han chot, "
                  + "{Stale} loi goi cho cua yeu cau da dong, {Closed} nguoi dang den o yeu cau da dong, "
                  + "{Purged} phieu khai truoc het han, {Offers} dang ky hien qua han",
                    expiredCalls, failedRequests,
                    housekeeping.ExpiredPending, housekeeping.ClosedAccepted, purged, offers);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            // Mot lan quet that bai khong duoc phep lam chet ca tac vu nen.
            // Ghi log roi cho lan quet sau thu lai.
            _logger.LogError(e, "Loi khi don du lieu het han");
        }
    }
}