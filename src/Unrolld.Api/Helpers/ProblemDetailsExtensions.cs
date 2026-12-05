using Microsoft.AspNetCore.Mvc;

namespace Unrolld.Api.Helpers;

public static class ProblemDetailsExtensions
{
    public static IMvcBuilder AddApiControllers(this IServiceCollection services)
        => services.AddControllers(options => options.Filters.Add<ProblemDetailsResultFilter>());
}
