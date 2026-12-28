using Unrolld.Api.Extensions;
using Unrolld.Business.Extensions;
using Unrolld.Data.Extensions;
using Unrolld.Jobs.Extensions;

var builder = WebApplication.CreateBuilder(args);
builder.AddRuntimeCredentials();
builder.AddProductionConsoleLogging();

builder.Services
    .AddData(builder.Configuration)
    .AddBusiness(builder.Configuration, Environment.GetEnvironmentVariable("TZ"))
    .AddJobs();

builder.Services.AddJwtAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddAuthorizationPolicies();
builder.Services.AddAuthRateLimiting();
builder.Services.AddApiControllers();
builder.Services.AddOpenApi();
builder.Services.AddSwaggerWithJwt();

var app = builder.Build();

app.ValidateFileStorage();
app.ApplyMigrations();
app.UseTrustedForwardedHeaders();
app.UseAppMiddleware();
app.UseSwaggerInDevelopment();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await app.RunAsync();

public partial class Program
{
    protected Program() { }
}
