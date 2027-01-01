using System.Net;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using System.Threading.RateLimiting;

public partial class Program
{
    internal static void AddHttpPolicies(
        WebApplicationBuilder builder,
        IPAddress[] trustedProxies)
    {
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders =
                ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var proxy in trustedProxies)
            {
                options.KnownProxies.Add(proxy);
            }
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.AddPolicy("file-preview", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 24,
                    Window = TimeSpan.FromMinutes(1),
                    AutoReplenishment = true
                }));
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("classroom-repair-report", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(10),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("public-auth", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("sensitive-auth", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("captcha-challenge", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("token-refresh", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 600,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("official-verification", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
            options.AddPolicy("app-updates", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });

        builder.Services.AddCors(options =>
        {
            options.AddPolicy("Web", policy =>
            {
                var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                    ?? [];
                if (origins.Length > 0)
                {
                    policy.WithOrigins(origins)
                        .AllowAnyHeader()
                        .AllowAnyMethod()
                        .WithExposedHeaders("Content-Disposition");
                }
            });
        });

        builder.Services.AddResponseCompression(options => options.EnableForHttps = true);
        builder.Services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = problemContext =>
            {
                var problem = problemContext.ProblemDetails;
                problem.Extensions.TryAdd("code", $"http.{problem.Status ?? 500}");
                problem.Extensions.TryAdd("traceId", problemContext.HttpContext.TraceIdentifier);
            };
        });
        builder.Services.AddExceptionHandler(options =>
        {
            options.ExceptionHandler = async context =>
            {
                var exception = context.Features
                    .Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
                var isConstraintConflict = exception is DbUpdateException;
                var statusCode = isConstraintConflict
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status500InternalServerError;
                var localizer = context.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();
                var code = isConstraintConflict
                    ? "data.constraint_conflict"
                    : "server.unhandled_error";
                context.Response.StatusCode = statusCode;
                await Results.Problem(
                        title: localizer[isConstraintConflict
                            ? "Errors.ConstraintConflict.Title"
                            : "Errors.Unhandled.Title"],
                        detail: isConstraintConflict
                            ? localizer["Errors.ConstraintConflict.Detail"]
                            : builder.Environment.IsDevelopment()
                                ? exception?.Message
                                : localizer["Errors.Unhandled.Detail"],
                        statusCode: statusCode,
                        extensions: new Dictionary<string, object?>
                        {
                            ["code"] = code,
                            ["traceId"] = context.TraceIdentifier
                        })
                    .ExecuteAsync(context);
            };
        });
    }
}
