using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace Unrolld.Api.Extensions;

public static class FrontendExtensions
{
    private static readonly PathString[] ReservedPaths = ["/api", "/assets", "/fonts", "/reference-art", "/openapi", "/swagger"];

    public static void UseFrontendAssets(this WebApplication app)
    {
        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
        app.UseStaticFiles(new StaticFileOptions
        {
            ContentTypeProvider = contentTypes,
            OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
                context.Context.Request.Path.StartsWithSegments("/assets")
                    ? "public, max-age=31536000, immutable"
                    : "no-cache"
        });
    }

    public static void UseFrontendFallback(this WebApplication app)
    {
        var document = app.Environment.WebRootFileProvider.GetFileInfo("index.html");
        if (document.Exists)
            app.Use(next => context => IsFrontendNavigation(context)
                ? SendFrontendAsync(context, document)
                : next(context));
    }

    private static bool IsFrontendNavigation(HttpContext context)
    {
        if (context.GetEndpoint() is not null || (!HttpMethods.IsGet(context.Request.Method)
            && !HttpMethods.IsHead(context.Request.Method)))
            return false;

        var path = context.Request.Path;
        return !Path.HasExtension(path.Value) && !ReservedPaths.Any(prefix => path.StartsWithSegments(prefix));
    }

    private static Task SendFrontendAsync(HttpContext context, IFileInfo document)
    {
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.ContentLength = document.Length;
        return HttpMethods.IsHead(context.Request.Method)
            ? Task.CompletedTask
            : context.Response.SendFileAsync(document, context.RequestAborted);
    }
}
