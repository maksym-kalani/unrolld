using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Unrolld.Api.Errors;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Auth;

namespace Unrolld.Api.Tests.Errors;

public class ProblemDetailsResultFilterTests
{
    private readonly ProblemDetailsResultFilter sut = new();

    [Theory]
    [InlineData(400, "Bad Request")]
    [InlineData(401, "Unauthorized")]
    [InlineData(403, "Forbidden")]
    [InlineData(404, "Not Found")]
    [InlineData(409, "Conflict")]
    [InlineData(500, "Internal Server Error")]
    public void OnResultExecuting_OnError_ReplacesUnsafeValueWithSafeProblem(int status, string title)
    {
        // Arrange
        var original = new ObjectResult(new ProblemDetails
        {
            Status = status,
            Title = "private-canary",
            Detail = "private-canary",
            Extensions = { ["internal"] = "private-canary" }
        });
        var context = CreateContext(original);

        // Act
        sut.OnResultExecuting(context);

        // Assert
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.NotSame(original, result);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal("application/problem+json", Assert.Single(result.ContentTypes));
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal(status, problem.Status);
        Assert.Equal(title, problem.Title);
        Assert.NotNull(problem.Type);
        Assert.Equal(status == 500 ? StringConstants.InternalError : null, problem.Detail);
        Assert.Equal("/", problem.Instance);
        Assert.Equal("filter-trace", problem.Extensions["traceId"]);
        Assert.Single(problem.Extensions);
    }

    [Fact]
    public void OnResultExecuting_OnValidationError_KeepsKnownFieldsAndMapsUnknownKeysToRequest()
    {
        // Arrange
        var validation = new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["UserName"] = ["private-canary"],
            ["password"] = ["secret-canary"],
            ["input"] = ["private-canary"],
            ["$.private-canary"] = ["secret-canary"],
            ["unknown"] = ["private-canary"]
        });
        var context = CreateContext(new BadRequestObjectResult(validation));
        context.ActionDescriptor.Parameters.Add(new ParameterDescriptor
        {
            Name = "input",
            ParameterType = typeof(LoginRequest)
        });

        // Act
        sut.OnResultExecuting(context);

        // Assert
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal("application/problem+json", Assert.Single(result.ContentTypes));
        var problem = Assert.IsType<ValidationProblemDetails>(result.Value);
        Assert.Equal(400, problem.Status);
        Assert.Equal("filter-trace", problem.Extensions["traceId"]);
        var errors = problem.Errors;
        string[] expectedFields = ["UserName", "input", "password", "request"];
        Assert.Equal(expectedFields, errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(errors.Values, messages => Assert.Equal(StringConstants.InvalidField, Assert.Single(messages)));
        Assert.Single(problem.Extensions);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(404)]
    [InlineData(405)]
    public void OnResultExecuting_OnStatusCodeResult_CreatesProblem(int status)
    {
        // Arrange
        var context = CreateContext(new StatusCodeResult(status));

        // Act
        sut.OnResultExecuting(context);

        // Assert
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal(status, Assert.IsType<ProblemDetails>(result.Value).Status);
    }

    [Fact]
    public void OnResultExecuting_OnSuccess_LeavesResultUnchanged()
    {
        // Arrange
        var original = new OkObjectResult(new { Name = "unchanged" });
        var context = CreateContext(original);

        // Act
        sut.OnResultExecuting(context);

        // Assert
        Assert.Same(original, context.Result);
    }

    public static TheoryData<IActionResult> UnspecifiedStatusCases => new()
    {
        new EmptyResult(),
        new ObjectResult(null),
        new ObjectResult("unchanged"),
        new ObjectResult(new ProblemDetails()),
        new JsonResult("unchanged")
    };

    [Theory]
    [MemberData(nameof(UnspecifiedStatusCases))]
    public void OnResultExecuting_OnUnspecifiedStatus_LeavesResultUnchanged(IActionResult original)
    {
        // Arrange
        var context = CreateContext(original);

        // Act
        sut.OnResultExecuting(context);

        // Assert
        Assert.Same(original, context.Result);
        Assert.Empty(context.HttpContext.Response.Headers);
    }

    [Theory]
    [InlineData(399, 500)]
    [InlineData(400, 200)]
    public void OnResultExecuting_OnExplicitObjectStatus_OverridesEmbeddedStatus(int status, int embeddedStatus)
    {
        // Arrange
        var original = new ObjectResult(new ProblemDetails { Status = embeddedStatus }) { StatusCode = status };
        var context = CreateContext(original);

        // Act
        sut.OnResultExecuting(context);

        // Assert
        if (status < 400)
        {
            Assert.Same(original, context.Result);
        }
        else
        {
            var result = Assert.IsType<ObjectResult>(context.Result);
            Assert.NotSame(original, result);
            Assert.Equal(status, result.StatusCode);
            Assert.Equal(status, Assert.IsType<ProblemDetails>(result.Value).Status);
        }
    }

    private static ResultExecutingContext CreateContext(IActionResult result)
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = "filter-trace" };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor { Parameters = [] });
        return new ResultExecutingContext(actionContext, [], result, new object());
    }
}
