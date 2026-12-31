using Microsoft.AspNetCore.Mvc;
using Unrolld.Api.Errors;

namespace Unrolld.Api.Extensions;

public static class ProblemDetailsExtensions
{
    public static IMvcBuilder AddApiControllers(this IServiceCollection services)
        => services.AddControllers(options => options.Filters.Add<ProblemDetailsResultFilter>());
}
