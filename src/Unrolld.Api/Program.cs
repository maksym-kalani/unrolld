using Unrolld.Api.Extensions;
using Unrolld.Business.Extensions;
using Unrolld.Data.Extensions;
using Unrolld.Jobs.Extensions;

var webRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    WebRootPath = Directory.Exists(webRoot) ? webRoot : null
});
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
app.UseFrontendAssets();
app.UseAppMiddleware();
app.UseSwaggerInDevelopment();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseFrontendFallback();
app.MapControllers();

await app.RunAsync();

public partial class Program
{
    protected Program() { }
}
