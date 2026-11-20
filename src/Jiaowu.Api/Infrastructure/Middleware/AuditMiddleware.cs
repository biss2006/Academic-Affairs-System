using System.Diagnostics;
using System.Security.Claims;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Infrastructure.Middleware;

public sealed class AuditMiddleware(
    RequestDelegate next,
    IServiceScopeFactory scopeFactory,
    ILogger<AuditMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var startedAt = Stopwatch.GetTimestamp();
        Exception? requestException = null;
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            requestException = exception;
            throw;
        }
        finally
        {
            var statusCode = requestException switch
            {
                OperationCanceledException when context.RequestAborted.IsCancellationRequested => 499,
                null => context.Response.StatusCode,
                _ => StatusCodes.Status500InternalServerError
            };
            if (context.Request.Path.StartsWithSegments("/api/student-disciplines") || ShouldPersist(context.Request.Method, statusCode, requestException))
            {
                var entry = new AuditLog
                {
                    UserId = Guid.TryParse(
                        context.User.FindFirstValue(ClaimTypes.NameIdentifier),
                        out var userId)
                        ? userId
                        : null,
                    UserName = context.User.Identity?.Name,
                    Method = context.Request.Method,
                    Path = context.Request.Path,
                    StatusCode = statusCode,
                    IpAddress = context.Connection.RemoteIpAddress?.ToString(),
                    RequestId = context.TraceIdentifier,
                    DurationMilliseconds = (long)Math.Ceiling(
                        Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds),
                    UserAgent = Normalize(context.Request.Headers.UserAgent.ToString(), 500),
                    ErrorType = requestException?.GetType().Name
                };

                await PersistAsync(entry);
            }
        }
    }

    private async Task PersistAsync(AuditLog entry)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AuditLogs.Add(entry);
            await db.SaveChangesAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            // Audit persistence must never replace or abort the business response.
            logger.LogError(
                exception,
                "Unable to persist API audit event for request {RequestId}.",
                entry.RequestId);
        }
    }

    private static string? Normalize(string? value, int maximumLength) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Length <= maximumLength
                ? value
                : value[..maximumLength];

    private static bool ShouldPersist(
        string method,
        int statusCode,
        Exception? exception) =>
        exception is not null ||
        statusCode >= StatusCodes.Status400BadRequest ||
        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method));
}
