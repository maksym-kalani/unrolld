using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using NSubstitute;
using Unrolld.Middleware;

namespace Unrolld.Api.Tests.Middleware;

public sealed class ApiErrorCacheControlMiddlewareTests
{
    [Theory]
    [InlineData("/api", 399, true, false)]
    [InlineData("/api/files", 400, true, true)]
    [InlineData("/api/files", 599, true, true)]
    [InlineData("/api/files", 600, true, false)]
    [InlineData("/apiary", 500, false, false)]
    public async Task InvokeAsync_OnPathAndFinalStatus_ChangesCacheOnlyForApiErrors(
        string path, int status, bool registerCallback, bool noStore)
    {
        // Arrange
        var response = Substitute.For<IHttpResponseFeature>();
        response.StatusCode = 200;
        response.Headers = new HeaderDictionary { ["Cache-Control"] = "existing" };
        Func<object, Task>? callback = null;
        object? state = null;
        response.When(feature => feature.OnStarting(Arg.Any<Func<object, Task>>(), Arg.Any<object>()))
            .Do(call =>
            {
                callback = call.Arg<Func<object, Task>>();
                state = call.Arg<object>();
            });
        var context = new DefaultHttpContext();
        context.Features.Set(response);
        context.Request.Path = path;
        var next = Substitute.For<RequestDelegate>();
        next(context).Returns(_ =>
        {
            response.StatusCode = status;
            return Task.CompletedTask;
        });
        var sut = new ApiErrorCacheControlMiddleware(next);

        // Act
        await sut.InvokeAsync(context);
        if (callback is not null)
            await callback(state!);

        // Assert
        await next.Received(1)(context);
        response.Received(registerCallback ? 1 : 0).OnStarting(Arg.Any<Func<object, Task>>(), Arg.Any<object>());
        Assert.Equal(noStore ? "no-store" : "existing", context.Response.Headers.CacheControl.ToString());
        Assert.Equal(status, context.Response.StatusCode);
    }
}
