using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Unrolld.Api.Helpers;
using Unrolld.Business.Models.Auth;

namespace Unrolld.Api.Tests.Helpers;

[ApiController]
[Route("problems")]
public class ProblemDetailsProbeController(Exception exception) : ControllerBase
{
    [HttpGet("controller-problem/{status:int}")]
    public IActionResult ControllerProblem(int status)
        => new ObjectResult(new ProblemDetails
        {
            Status = status,
            Title = exception.Message,
            Detail = "private-canary diagnostics",
            Instance = "/private-canary",
            Extensions = { ["private-canary"] = "private-canary" }
        });

    [HttpGet("controller-error/{shape}")]
    public IActionResult ControllerError(string shape)
        => shape switch
        {
            "status" => BadRequest(),
            "object" => BadRequest(new { message = "private-canary" }),
            "json" => new JsonResult(new { message = "private-canary" }) { StatusCode = 400 },
            "content" => new ContentResult { Content = "private-canary", StatusCode = 400, ContentType = "text/plain" },
            _ => ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["private-canary"] = ["private-canary"] }))
        };

    [HttpGet("identifier/{id}")]
    public IActionResult Identifier(Guid id) => Ok(new { id });

    [HttpGet("exception")]
    public IActionResult Exception() => throw exception;

    [HttpGet("limited")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public IActionResult Limited() => Ok();

    [HttpGet("admin")]
    [Authorize(Policy = AppPolicies.RequireAdmin)]
    public IActionResult Admin() => Ok();

    [HttpGet("query")]
    public IActionResult Query([FromQuery] int page) => Ok(new { page });

    [HttpPost("body")]
    public IActionResult Body(ProblemDetailsProbeRequest request) => Ok(request);
}
