using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;
using Unrolld.Api.Helpers;
using Unrolld.Business.Constants;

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

        Dictionary<string, string[]>? errors = null;
        if (HasInvalidFollowFilter(query, "following"))
            (errors ??= [])["following"] = [StringConstants.InvalidFollowFilter];
        if (HasInvalidFollowFilter(query, "followers"))
            (errors ??= [])["followers"] = [StringConstants.InvalidFollowFilter];
        if (errors is not null)
        {
            await ProblemDetailsHelper.WriteAsync(context.HttpContext, StatusCodes.Status400BadRequest, errors: errors);
            return;
        }

        await next();
    }

    private static bool HasInvalidFollowFilter(IQueryCollection query, string field)
    {
        bool? filter = null;
        foreach (var value in StringValues.Concat(query[field], query[$"request.{field}"]))
        {
            if (value?.Contains('\0') == true || !bool.TryParse(value, out var parsed)
                || (filter.HasValue && filter.Value != parsed))
                return true;
            filter = parsed;
        }

        return false;
    }
}
