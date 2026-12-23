using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Unrolld.Api.Errors;

namespace Unrolld.Api.Filters;

public sealed class OrdinaryUserQueryFilter : IAsyncResourceFilter
{
    private static readonly HashSet<string> ProtectedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Email", "Role", "Roles", "IsBanned", "IsDeleted"
    };

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var query = context.HttpContext.Request.Query;
        bool protectedKey = query.Keys.Any(key => key.Split(['.', '[', ']'], StringSplitOptions.RemoveEmptyEntries)
            .Any(ProtectedFields.Contains));
        bool protectedSort = query.Where(pair => pair.Key.Split(['.', '[', ']'], StringSplitOptions.RemoveEmptyEntries)
                .Any(segment => segment.Equals("SortBy", StringComparison.OrdinalIgnoreCase)))
            .SelectMany(pair => pair.Value)
            .Any(value => value is not null && ProtectedFields.Contains(value));
        if (protectedKey || protectedSort)
        {
            await ProblemDetailsHelper.WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden);
            return;
        }

        await next();
    }
}
