using BloodDispatch.Domain.Enums;
using BloodDispatch.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

// =====================================================================
// DON LOI GOI "TREO"
//
// Chi muc UX_Calls_Donor_Live cho moi nguoi hien toi da mot loi goi song
// (Pending hoac Accepted). Muon vay thi loi goi song phai THAT SU con song:
// neu yeu cau da dong ma loi goi van ghi Pending / Accepted, nguoi hien do
// bi khoa, khong benh vien nao goi duoc nua. Lop nay dua cac loi goi do ve
// trang thai ket thuc:
//
//   1. Pending ma da het han, hoac yeu cau khong con mo -> Expired
//   2. Accepted ma yeu cau qua han chot / bi huy        -> RequestClosed
//   3. Accepted ma yeu cau da du mau tu hon 6 gio truoc  -> RequestClosed
//      (trong 6 gio dau van de nguyen: nguoi do co the dang den that, dieu
//      phoi vien van xac nhan Da hien duoc)
//
// Dung cap nhat qua doi tuong theo doi (khong dung ExecuteUpdate) de giu
// kiem tra concurrency token tren ResponseStatus: neu nguoi hien vua bam
// tra loi dung luc quet, lan quet nay bo qua, phut sau quet lai.
// So luong ban ghi moi lan rat nho nen khong anh huong hieu nang.
// =====================================================================

public static class CallHousekeeping
{
    /// <summary>Thoi gian giu trang thai "dang den" sau khi yeu cau du mau.</summary>
    public static readonly TimeSpan FulfilledGrace = TimeSpan.FromHours(6);

    public sealed record Result(int ExpiredPending, int ClosedAccepted);

    public static async Task<Result> SweepAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct = default)
    {
        var fulfilledBefore = now - FulfilledGrace;

        var stalePending = await db.Calls
            .Where(c => c.ResponseStatus == CallResponseStatus.Pending
                     && (c.ExpiresAt < now
                         || c.CallRound.BloodRequest.Status != RequestStatus.Open))
            .ToListAsync(ct);

        var staleAccepted = await db.Calls
            .Where(c => c.ResponseStatus == CallResponseStatus.Accepted
                     && (c.CallRound.BloodRequest.Status == RequestStatus.Failed
                         || c.CallRound.BloodRequest.Status == RequestStatus.Cancelled
                         || (c.CallRound.BloodRequest.Status == RequestStatus.Fulfilled
                             && c.CallRound.BloodRequest.ClosedAt != null
                             && c.CallRound.BloodRequest.ClosedAt < fulfilledBefore)))
            .ToListAsync(ct);

        if (stalePending.Count == 0 && staleAccepted.Count == 0)
            return new Result(0, 0);

        foreach (var c in stalePending)
            c.ResponseStatus = CallResponseStatus.Expired;

        foreach (var c in staleAccepted)
            c.ResponseStatus = CallResponseStatus.RequestClosed;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Co thao tac khac vua doi trang thai mot trong cac loi goi nay.
            // Bo lan nay, khong de doi tuong theo doi cu lam hong lan sau.
            db.ChangeTracker.Clear();
            return new Result(0, 0);
        }

        return new Result(stalePending.Count, staleAccepted.Count);
    }
}
