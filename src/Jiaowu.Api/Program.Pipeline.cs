using System.Globalization;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Middleware;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Plugins;
using Microsoft.EntityFrameworkCore;
using Swashbuckle.AspNetCore.SwaggerUI;

public partial class Program
{
    internal static void ConfigureApiPipeline(
        WebApplication app,
        BrandingOptions brandingOptions,
        string swaggerDocumentVersion)
    {
        app.UseForwardedHeaders();
        app.UseRequestLocalization();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers.ContentLanguage = CultureInfo.CurrentUICulture.Name;
                    return Task.CompletedTask;
                });
            }

            await next();
        });
        app.UseExceptionHandler();
        app.UseResponseCompression();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/swagger"))
            {
                var isEnabled = await context.RequestServices
                    .GetRequiredService<AppDbContext>()
                    .SystemFeatureSettings
                    .AsNoTracking()
                    .Where(x => x.Key == SystemFeatureKeys.SwaggerDocumentation)
                    .Select(x => (bool?)x.IsEnabled)
                    .SingleOrDefaultAsync(context.RequestAborted) ?? false;
                if (!isEnabled)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }

            await next();
        });
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint(
                $"/swagger/{swaggerDocumentVersion}/swagger.json",
                $"{brandingOptions.ProductName} API {swaggerDocumentVersion}");
            options.DocExpansion(DocExpansion.None);
            options.DefaultModelsExpandDepth(-1);
            options.DefaultModelExpandDepth(1);
            options.EnableFilter();
        });

        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context =>
            {
                if (context.Context.Request.Path.StartsWithSegments("/assets"))
                {
                    context.Context.Response.Headers.CacheControl =
                        "public,max-age=31536000,immutable";
                }
                else if (string.Equals(
                             Path.GetExtension(context.File.Name),
                             ".html",
                             StringComparison.OrdinalIgnoreCase))
                {
                    context.Context.Response.Headers.CacheControl = "no-cache,no-store";
                }
            }
        });
        app.UseCors("Web");
        app.UseMiddleware<AuditMiddleware>();
        app.UseRateLimiter();
        app.UseMiddleware<SlowRequestLoggingMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<PluginAvailabilityMiddleware>();
        app.MapControllers();
        app.MapGet("/health/live", () => Results.Ok(new { Status = "healthy" }))
            .AllowAnonymous();
        app.MapGet("/health", CheckDatabaseHealthAsync).AllowAnonymous();
        app.MapGet("/health/ready", CheckDatabaseHealthAsync).AllowAnonymous();
        app.MapGet("/health/cache", CheckCacheHealthAsync).AllowAnonymous();
        app.MapGet("/health/messaging", CheckMessagingHealthAsync).AllowAnonymous();
        app.MapFallback(async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api") ||
                context.Request.Path.StartsWithSegments("/health") ||
                context.Request.Path.StartsWithSegments("/swagger"))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            var webRoot = app.Environment.WebRootPath
                ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
            var indexPath = Path.Combine(webRoot, "index.html");
            if (!File.Exists(indexPath))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            context.Response.Headers.CacheControl = "no-cache,no-store";
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(indexPath);
        }).AllowAnonymous();
    }
}
