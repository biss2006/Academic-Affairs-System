using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

public partial class Program
{
    internal static async Task<IResult> CheckDatabaseHealthAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? Results.Ok(new { Status = "healthy" })
                : Results.Json(
                    new { Status = "unhealthy" },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch
        {
            return Results.Json(
                new { Status = "unhealthy" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    internal static async Task<IResult> CheckCacheHealthAsync(
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var distributedCache = services.GetService<IDistributedCache>();
        if (distributedCache is null)
            return Results.Ok(new { Status = "disabled", Backend = "memory" });

        try
        {
            await distributedCache.GetAsync(
                "jiaowu:health:probe",
                cancellationToken);
            return Results.Ok(new { Status = "healthy", Backend = "redis" });
        }
        catch
        {
            return Results.Json(
                new { Status = "unhealthy", Backend = "redis" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    internal static async Task<IResult> CheckMessagingHealthAsync(
        IBackgroundJobTransport transport,
        BackgroundJobMonitoringService monitoring,
        CancellationToken cancellationToken)
    {
        var healthy = await transport.CheckHealthAsync(cancellationToken);
        var backend = transport.IsDurable ? "rabbitmq" : "memory";
        try
        {
            var backlog = await monitoring.GetSnapshotAsync(cancellationToken);
            return healthy
                ? Results.Ok(new
                {
                    Status = "healthy",
                    Backend = backend,
                    Backlog = backlog
                })
                : Results.Json(
                    new
                    {
                        Status = "unhealthy",
                        Backend = backend,
                        Backlog = backlog
                    },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch
        {
            return Results.Json(
                new
                {
                    Status = "unhealthy",
                    Backend = backend,
                    Backlog = (object?)null
                },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
