using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Unrolld.Api.Helpers;
using Unrolld.Business.Configuration;
using Unrolld.Business.Interfaces;
using Unrolld.Data;
using Unrolld.Middleware;

namespace Unrolld.Api.Extensions;

public static class WebApplicationExtensions
{
    extension(WebApplication app)
    {
        public WebApplication ValidateFileStorage()
        {
            var settings = app.Services.GetRequiredService<IOptions<StoredFileSettings>>().Value;
            var fileSystem = app.Services.GetRequiredService<IFileSystem>();
            var path = settings.RootPath;
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || !fileSystem.DirectoryExists(path))
                throw new InvalidOperationException("FileStorage:RootPath must be an existing absolute directory.");

            var root = fileSystem.ResolveDirectory(path);
            var webRoot = fileSystem.ResolveDirectory(app.Environment.WebRootPath
                ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"));
            var relative = Path.GetRelativePath(webRoot, root);
            if (!Path.IsPathRooted(relative) && relative != ".."
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidOperationException("FileStorage:RootPath must be outside the web root.");
            if (fileSystem.HasGroupOrOtherWriteMode(root))
                throw new InvalidOperationException("FileStorage:RootPath must not allow group or other writes.");
            var probe = Path.Combine(root, $".{Guid.NewGuid():N}.probe");
            using (var stream = fileSystem.CreateNew(probe))
                stream.Flush();
            fileSystem.Delete(probe);
            settings.RootPath = root;
            return app;
        }

        public WebApplication ApplyMigrations()
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.Migrate();
            return app;
        }

        public WebApplication UseAppMiddleware()
        {
            app.UseMiddleware<ApiErrorCacheControlMiddleware>();
            app.UseRouting();
            app.UseMiddleware<RequestLoggingMiddleware>();
            app.UseStatusCodePages(context => ProblemDetailsHelper.WriteAsync(context.HttpContext,
                context.HttpContext.Response.StatusCode));
            return app;
        }
    }
}
