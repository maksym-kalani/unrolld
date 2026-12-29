using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using NSubstitute;
using Unrolld.Api.Filters;

namespace Unrolld.Api.Tests.Filters;

public sealed class UserIdQueryFilterTests
{
    private readonly UserIdQueryFilter sut = new();

    [Theory]
    [InlineData(null, false)]
    [InlineData("", true)]
    [InlineData(" \t", true)]
    [InlineData("21", false)]
    public async Task OnResourceExecutionAsync_OnOptionalIdentifier_RejectsOnlySuppliedBlankText(string? id, bool rejected)
    {
        // Arrange
        using var output = new MemoryStream();
        var http = new DefaultHttpContext();
        http.Response.Body = output;
        http.Request.QueryString = id is null ? QueryString.Empty : QueryString.Create("id", id);
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var context = new ResourceExecutingContext(action, [], []);
        var next = Substitute.For<ResourceExecutionDelegate>();
        next().Returns(new ResourceExecutedContext(action, []));

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        await next.Received(rejected ? 0 : 1)();
        if (rejected)
        {
            Assert.Equal(StatusCodes.Status400BadRequest, http.Response.StatusCode);
            using var json = JsonDocument.Parse(output.ToArray());
            Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("id", out _));
        }
        else
            Assert.Empty(output.ToArray());
    }
}
