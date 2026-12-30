using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class OperationLoggingTests : IntegrationTestBase
{
    /// <inheritdoc />
    protected override void ConfigureEnvironment() =>
        Environment.Settings["Logging:LogLevel:Unrolld.Business.Services.AuthService"] = "Debug";

    [Fact]
    public async Task Auth_OnCompletedOperations_LogsStructuredStartsAndOutcomesWithoutPrivateValues()
    {
        // Arrange
        using var client = Environment.CreateClient();
        var registration = AccountAccessTests.Registration();

        // Act
        using var registered = await client.PostAsJsonAsync("/api/auth/register", registration);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var issued = await registered.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(issued);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = registration.UserName,
            Password = registration.Password
        });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest
        {
            RefreshToken = issued.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        using var forgot = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest
        {
            Email = registration.Email
        });
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        string proof = string.Empty;
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByEmailAsync(registration.Email);
            Assert.NotNull(user);
            proof = await manager.GeneratePasswordResetTokenAsync(user);
        });
        const string replacement = "ReplacementPassword1!";
        using var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = registration.Email,
            Token = proof,
            NewPassword = replacement
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        long id;
        await using (var db = Environment.CreateDbContext())
            id = (await db.Users.AsNoTracking().SingleAsync()).Id;
        var actor = new TestActor(id, registration.UserName, registration.Email, replacement);
        using var bearer = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var change = await bearer.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest
        {
            CurrentPassword = replacement,
            NewPassword = registration.Password
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        using var fresh = Environment.CreateBearerClient(await Environment.LoginAsync(
            new TestActor(id, registration.UserName, registration.Email, registration.Password)));
        using var revoke = await fresh.PostAsync("/api/auth/revoke", null);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        using var absentRecovery = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest
        {
            Email = "absent@example.test"
        });
        Assert.Equal(HttpStatusCode.OK, absentRecovery.StatusCode);

        // Assert
        var operations = Environment.Logs.Entries.Where(entry =>
            entry.Category == "Unrolld.Business.Services.AuthService" && entry.Exception is null).ToArray();
        string[] names = ["RegisterAsync", "LoginAsync", "RefreshTokenAsync", "ForgotPasswordAsync",
            "ResetPasswordAsync", "ChangePasswordAsync", "LogoutAsync"];
        foreach (var name in names)
        {
            var entries = operations.Where(entry => entry.State.Any(property =>
                property.Key == "Operation" && Equals(property.Value, name))).ToArray();
            Assert.Contains(entries, entry => entry.Level == LogLevel.Debug);
            Assert.Contains(entries, entry => entry.Level == LogLevel.Information && entry.State.Any(property =>
                property.Key == "Outcome" && Equals(property.Value, name == "ForgotPasswordAsync" ? "Accepted" : "Succeeded")));
        }
        var recoveryOutcomes = operations.Where(entry => entry.Level == LogLevel.Information
            && entry.State.Any(property => property.Key == "Operation" && Equals(property.Value, "ForgotPasswordAsync")))
            .ToArray();
        Assert.Equal(2, recoveryOutcomes.Length);
        Assert.Equal(recoveryOutcomes[0].Message, recoveryOutcomes[1].Message);
        Assert.All(operations, entry =>
        {
            Assert.All(entry.State, property => Assert.True(
                property.Key is "Operation" or "Outcome" or "{OriginalFormat}"));
            var template = Assert.Single(entry.State, property => property.Key == "{OriginalFormat}");
            Assert.Contains("{Operation}", Assert.IsType<string>(template.Value), StringComparison.Ordinal);
            foreach (var value in new[] { registration.UserName, registration.Email, registration.Password,
                issued.AccessToken, issued.RefreshToken, proof, replacement })
                Assert.DoesNotContain(value, entry.Message, StringComparison.Ordinal);
        });
    }
}
