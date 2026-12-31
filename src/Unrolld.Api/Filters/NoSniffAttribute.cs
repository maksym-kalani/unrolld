using Microsoft.AspNetCore.Mvc.Filters;

namespace Unrolld.Api.Filters;

[AttributeUsage(AttributeTargets.Method)]
public sealed class NoSniffAttribute : ActionFilterAttribute
{
    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context) =>
        context.HttpContext.Response.Headers.XContentTypeOptions = "nosniff";
}
