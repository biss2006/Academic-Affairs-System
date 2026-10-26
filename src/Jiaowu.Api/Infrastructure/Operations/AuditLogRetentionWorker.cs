using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Operations;

public sealed class AuditLogRetentionWorker(
    IServiceScopeFactory scopeFactory,
    OperationsOptions options,
    TimeProvider timeProvider,
    ILogger<AuditLogRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromHours(options.AuditCleanupIntervalHours),
            timeProvider);
        do
        {
            try
            {
                await CleanupOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(
                    exception,
                    "Audit log retention cleanup failed; the next scheduled run will retry.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task<int> CleanupOnceAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().UtcDateTime
            .AddDays(-options.AuditRetentionDays);
        var removed = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ids = await db.AuditLogs.AsNoTracking()
                .Where(x => x.CreatedAt < cutoff)
                .OrderBy(x => x.CreatedAt)
                .Select(x => x.Id)
                .Take(options.AuditCleanupBatchSize)
                .ToArrayAsync(cancellationToken);
            if (ids.Length == 0) break;

            foreach (var id in ids)
                db.AuditLogs.Remove(new AuditLog { Id = id, Method = "", Path = "" });
            await db.SaveChangesAsync(cancellationToken);
            removed += ids.Length;

            if (ids.Length < options.AuditCleanupBatchSize) break;
        }

        if (removed > 0)
        {
            logger.LogInformation(
                "Removed {Count} audit log records older than {Cutoff}.",
                removed,
                cutoff);
        }
        return removed;
    }
}
