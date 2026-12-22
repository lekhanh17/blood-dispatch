using BloodDispatch.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace BloodDispatch.Tests.Offers;

/// <summary>
/// Hai thao tac cham cung mot dong ma API chua tu xu ly: tra 409 "tai lai
/// roi thu lai", khong phai 500 kem chi tiet ky thuat.
/// </summary>
public class WriteConflictFilterTests
{
    private static ExceptionContext Run(Exception e)
    {
        var ctx = new ExceptionContext(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>()) { Exception = e };
        new WriteConflictFilter().OnException(ctx);
        return ctx;
    }

    [Fact]
    public void Xung_dot_ghi_tra_409()
    {
        var ctx = Run(new DbUpdateConcurrencyException("x"));
        Assert.True(ctx.ExceptionHandled);
        Assert.IsType<ConflictObjectResult>(ctx.Result);
    }

    [Fact]
    public void Loi_that_khong_bi_nuot()
    {
        Assert.False(Run(new DbUpdateException("cot qua dai")).ExceptionHandled);
        Assert.False(Run(new InvalidOperationException("x")).ExceptionHandled);
    }
}
