using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Unrolld.Api.Helpers;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Errors;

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

        Dictionary<string, string[]>? errors = null;
        if (context.Result is ObjectResult { Value: ValidationProblemDetails validation })
        {
            var fields = context.ActionDescriptor.Parameters
                .SelectMany(parameter => parameter.ParameterType.GetProperties()
                    .Select(property => property.Name).Append(parameter.Name))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            errors = validation.Errors.Keys
                .Select(key => fields.Contains(key) ? key : "request")
                .Distinct()
                .ToDictionary(key => key, _ => new[] { StringConstants.InvalidField });
        }

        var problem = ProblemDetailsHelper.Create(context.HttpContext, status.Value, errors: errors);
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
