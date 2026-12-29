using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;
using Unrolld.Api.Helpers;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Filters;

public sealed class UserIdQueryFilter : IAsyncResourceFilter
{
    /// <inheritdoc />
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var query = context.HttpContext.Request.Query;
        if (StringValues.Concat(query["id"], query["request.id"]).Any(string.IsNullOrWhiteSpace))
        {
            await ProblemDetailsHelper.WriteAsync(context.HttpContext, StatusCodes.Status400BadRequest,
                errors: new Dictionary<string, string[]> { ["id"] = [StringConstants.InvalidIdentifier] });
            return;
        }

        await next();
    }
}
