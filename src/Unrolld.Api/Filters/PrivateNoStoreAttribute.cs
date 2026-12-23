using Microsoft.AspNetCore.Mvc.Filters;

namespace Unrolld.Api.Filters;

[AttributeUsage(AttributeTargets.Method)]
public sealed class PrivateNoStoreAttribute : ActionFilterAttribute
{
    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context) =>
        context.HttpContext.Response.Headers.CacheControl = "private, no-store";
}
