using Unrolld.Api.Helpers;
using Unrolld.Business;
using Unrolld.Data;

var builder = WebApplication.CreateBuilder(args);
builder.AddProductionConsoleLogging();

builder.Services
    .AddData(builder.Configuration)
    .AddBusiness(builder.Configuration);

builder.Services.AddJwtAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddAuthorizationPolicies();
builder.Services.AddAuthRateLimiting();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddSwaggerWithJwt();

var app = builder.Build();

app.ApplyMigrations();
app.UseAppMiddleware();
app.UseDeveloperStubUi();
app.UseSwaggerInDevelopment();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await app.RunAsync();
