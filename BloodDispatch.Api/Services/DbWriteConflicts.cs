using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

/// <summary>
/// Nhan dien loi ghi do HAI thao tac dung nhau (khong phai loi that cua du
/// lieu). Dung chung cho DispatchService va ArrivalPrepService de hai noi
/// hieu "xung dot" giong het nhau.
/// </summary>
internal static class DbWriteConflicts
{
    /// <summary>
    /// Concurrency token khong khop (dong vua bi sua), hoac SQL Server bao
    /// trung khoa: 2601 = trung chi muc duy nhat, 2627 = trung khoa chinh.
    /// Cac loi khac (khoa ngoai, cot qua dai...) la loi that, khong duoc nuot.
    /// </summary>
    public static bool IsWriteConflict(DbUpdateException e) =>
        e is DbUpdateConcurrencyException
        || e.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 };
}
