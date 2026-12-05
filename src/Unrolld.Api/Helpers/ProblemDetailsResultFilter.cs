using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Helpers;

public class ProblemDetailsResultFilter : IAlwaysRunResultFilter
{
    /// <inheritdoc />
    public void OnResultExecuting(ResultExecutingContext context)
    {
        var status = context.Result switch
        {
            ObjectResult result => result.StatusCode ?? (result.Value as ProblemDetails)?.Status,
            IStatusCodeActionResult result => result.StatusCode,
            _ => null
        };
        if (status is not >= 400)
            return;

        var problem = ProblemDetailsHelper.Create(context.HttpContext, status.Value);
        if (context.Result is ObjectResult { Value: ValidationProblemDetails validation })
        {
            var fields = context.ActionDescriptor.Parameters
                .SelectMany(parameter => parameter.ParameterType.GetProperties()
                    .Select(property => property.Name).Append(parameter.Name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            problem.Extensions["errors"] = validation.Errors.Keys
                .Select(key => fields.Contains(key) ? key : "request")
                .Distinct()
                .ToDictionary(key => key, _ => new[] { StringConstants.InvalidField });
        }

        context.Result = new ObjectResult(problem)
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" }
        };
    }

    /// <inheritdoc />
    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
