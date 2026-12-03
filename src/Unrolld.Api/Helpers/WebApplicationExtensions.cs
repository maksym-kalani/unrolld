using Microsoft.EntityFrameworkCore;
using Unrolld.Data;
using Unrolld.Middleware;

namespace Unrolld.Api.Helpers;

public static class WebApplicationExtensions
{
    extension(WebApplication app)
    {
        public WebApplication ApplyMigrations()
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.Migrate();
            return app;
        }

        public WebApplication UseAppMiddleware()
        {
            app.UseMiddleware<ExceptionHandlingMiddleware>();
            app.UseMiddleware<RequestLoggingMiddleware>();
            app.UseStatusCodePages(context => ProblemDetailsHelper.WriteAsync(context.HttpContext,
                context.HttpContext.Response.StatusCode));
            app.UseRouting();
            return app;
        }

        public WebApplication UseSwaggerInDevelopment()
        {
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
                app.UseSwagger();
                app.UseSwaggerUI();
                app.MapSwagger();
            }

            return app;
        }
    }
}
