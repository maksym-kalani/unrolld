using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;
using NSubstitute;
using Unrolld.Api.Filters;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Tests.Filters;

public sealed class OrdinaryUserQueryFilterTests
{
    private readonly OrdinaryUserQueryFilter sut = new();

    [Theory]
    [InlineData("eMaIl")]
    [InlineData("request.Role")]
    [InlineData("request[Roles]")]
    [InlineData("request.IsBanned")]
    [InlineData("IsDeleted")]
    public async Task OnResourceExecutionAsync_OnProtectedKey_DeniesBeforeFollowValidation(string key)
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new()
        {
            [key] = StringValues.Empty,
            ["following"] = "invalid",
            ["followers"] = "invalid"
        }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        Assert.Equal(403, context.HttpContext.Response.StatusCode);
        AssertProblem(output, 403);
        await next.DidNotReceive()();
    }

    [Theory]
    [InlineData("SortBy", "Email")]
    [InlineData("request.SortBy", "Role")]
    [InlineData("request[SortBy]", "Roles")]
    [InlineData("request.sortby", "IsBanned")]
    [InlineData("sorting[SortBy][0]", "isdeleted")]
    public async Task OnResourceExecutionAsync_OnProtectedSortSegment_DeniesBeforeFollowValidation(string key, string field)
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new()
        {
            [key] = new StringValues([null, "UserName", field]),
            ["following"] = "invalid"
        }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        Assert.Equal(403, context.HttpContext.Response.StatusCode);
        AssertProblem(output, 403);
        await next.DidNotReceive()();
    }

    [Fact]
    public async Task OnResourceExecutionAsync_OnEmptyQuery_CallsNextWithoutWritingResponse()
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext([], output);
        var next = Substitute.For<ResourceExecutionDelegate>();
        next().Returns(new ResourceExecutedContext(context, []));

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        await next.Received(1)();
        Assert.Empty(output.ToArray());
        Assert.Null(context.Result);
    }

    [Fact]
    public async Task OnResourceExecutionAsync_OnSafeSortAndAbsentFollowFilters_CallsNext()
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new()
        {
            ["SortBy"] = new StringValues([null, "UserName"]),
            ["NotSortBy"] = "Email",
            ["search"] = "Email"
        }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();
        next().Returns(new ResourceExecutedContext(context, []));

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        await next.Received(1)();
        Assert.Empty(output.ToArray());
    }

    [Theory]
    [InlineData("following", "true")]
    [InlineData("followers", "false")]
    public async Task OnResourceExecutionAsync_OnSingleFollowValue_CallsNext(string field, string value)
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new() { [field] = value }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();
        next().Returns(new ResourceExecutedContext(context, []));

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        await next.Received(1)();
        Assert.Empty(output.ToArray());
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task OnResourceExecutionAsync_OnConsistentRepeatedValues_CallsNext(string value)
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new()
        {
            ["following"] = new StringValues([value, value]),
            ["request.following"] = value,
            ["followers"] = value,
            ["request.followers"] = value
        }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();
        next().Returns(new ResourceExecutedContext(context, []));

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        await next.Received(1)();
        Assert.Empty(output.ToArray());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("true\0")]
    public async Task OnResourceExecutionAsync_OnInvalidFollowingValue_WritesValidationProblem(string? value)
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new() { ["following"] = new StringValues([value]) }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        Assert.Equal(400, context.HttpContext.Response.StatusCode);
        AssertProblem(output, 400, "following");
        await next.DidNotReceive()();
    }

    [Theory]
    [InlineData("following", "true", "false")]
    [InlineData("followers", "false", "true")]
    public async Task OnResourceExecutionAsync_OnConflictingPlainAndPrefixedValues_WritesFieldError(
        string field, string first, string second)
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new() { [field] = first, ["request." + field] = second }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        Assert.Equal(400, context.HttpContext.Response.StatusCode);
        AssertProblem(output, 400, field);
        await next.DidNotReceive()();
    }

    [Fact]
    public async Task OnResourceExecutionAsync_OnBothInvalidFilters_ReturnsBothErrorsWithoutCallingNext()
    {
        // Arrange
        using var output = new MemoryStream();
        var context = CreateContext(new()
        {
            ["following"] = new StringValues([null]),
            ["request.followers"] = "false\0"
        }, output);
        var next = Substitute.For<ResourceExecutionDelegate>();

        // Act
        await sut.OnResourceExecutionAsync(context, next);

        // Assert
        Assert.Equal(400, context.HttpContext.Response.StatusCode);
        AssertProblem(output, 400, "followers", "following");
        await next.DidNotReceive()();
    }

    private static ResourceExecutingContext CreateContext(Dictionary<string, StringValues> query, Stream output)
    {
        var http = new DefaultHttpContext { TraceIdentifier = "query-filter-trace" };
        http.Request.Query = new QueryCollection(query);
        http.Response.Body = output;
        return new ResourceExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), [], []);
    }

    private static void AssertProblem(MemoryStream output, int status, params string[] fields)
    {
        using var json = JsonDocument.Parse(output.ToArray());
        Assert.Equal(status, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("query-filter-trace", json.RootElement.GetProperty("traceId").GetString());
        if (fields.Length == 0)
        {
            Assert.False(json.RootElement.TryGetProperty("errors", out _));
        }
        else
        {
            var errors = json.RootElement.GetProperty("errors");
            Assert.Equal(fields.Order(StringComparer.Ordinal), errors.EnumerateObject().Select(error => error.Name).Order(StringComparer.Ordinal));
            Assert.All(errors.EnumerateObject(), error =>
                Assert.Equal(StringConstants.InvalidFollowFilter, Assert.Single(error.Value.EnumerateArray()).GetString()));
        }
    }
}
