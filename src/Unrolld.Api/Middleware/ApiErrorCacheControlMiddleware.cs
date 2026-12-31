namespace Unrolld.Middleware;

public sealed class ApiErrorCacheControlMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
            context.Response.OnStarting(() =>
            {
                if (context.Response.StatusCode is >= StatusCodes.Status400BadRequest and <= 599)
                    context.Response.Headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });

        return next(context);
    }
}
