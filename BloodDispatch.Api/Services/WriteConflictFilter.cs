using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Api.Services;

/// <summary>
/// Luoi do cuoi cho xung dot ghi. Donor.LastDonationDate la concurrency token
/// nen MOI API sua ho so nguoi hien (san sang, vi tri, dong y lien he...) deu
/// co the dung nhau voi luc benh vien ghi nhan lan hien. Cac luong chinh da tu
/// bat va bao loi rieng; cho nao chua bat thi tra 409 o day thay vi 500.
/// Loi that (khoa ngoai, cot qua dai...) van la 500 de con lo ra ma sua.
/// </summary>
public sealed class WriteConflictFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not DbUpdateException e || !DbWriteConflicts.IsWriteConflict(e)) return;

        context.Result = new ConflictObjectResult(new
        {
            message = "Du lieu vua duoc cap nhat o noi khac. Hay tai lai roi thu lai."
        });
        context.ExceptionHandled = true;
    }
}
