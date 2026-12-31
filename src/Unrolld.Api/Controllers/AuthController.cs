using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Unrolld.Api.Attributes;
using Unrolld.Api.Constants;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;

namespace Unrolld.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true)]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public class AuthController(IAuthService authService) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request, CancellationToken ct = default)
    {
        var response = await authService.RegisterAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request, CancellationToken ct = default)
    {
        var response = await authService.LoginAsync(request, ct);
        return Ok(response);
    }

    [AllowAnonymous]
    [HttpPost("session")]
    public async Task<ActionResult<AuthResponse>> RestoreSession(CancellationToken ct = default)
    {
        var response = await authService.RestoreBrowserSessionAsync(ct);
        return Ok(response);
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshTokenRequest request,
        CancellationToken ct = default)
    {
        var response = await authService.RefreshTokenAsync(request, ct);
        return Ok(response);
    }

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken ct = default)
    {
        await authService.ForgotPasswordAsync(request, ct);
        return Ok();
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    [SkipBodyLogging]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken ct = default)
    {
        await authService.ResetPasswordAsync(request, ct);
        return Ok();
    }

    [Authorize]
    [HttpPost("revoke")]
    public async Task<IActionResult> Revoke(CancellationToken ct = default)
    {
        await authService.LogoutAsync(ct);
        return NoContent();
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct = default)
    {
        await authService.ChangePasswordAsync(request, ct);
        return NoContent();
    }
}
