using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

public sealed record BackgroundJobBacklogSnapshot(
    int Pending,
    int Publishing,
    int Published,
    int Processing,
    int ExpiredLeases,
    DateTime? OldestUnfinishedAt,
    double? OldestUnfinishedAgeSeconds)
{
    public int DeferredPending { get; init; }
    public DateTime? NextRetryAt { get; init; }
}

public sealed class BackgroundJobMonitoringService(AppDbContext db)
{
    public async Task<BackgroundJobBacklogSnapshot> GetSnapshotAsync(
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var counts = await db.BackgroundJobOutboxMessages.AsNoTracking()
            .Where(x => x.State != BackgroundJobOutboxState.Completed)
            .GroupBy(x => x.State)
            .Select(group => new
            {
                State = group.Key,
                Count = group.Count(),
                Oldest = group.Min(x => (DateTime?)x.CreatedAt),
                Expired = group.Count(x => x.LeaseExpiresAt < now),
                Deferred = group.Count(x => x.LeaseExpiresAt > now),
                Next = group.Min(x => x.LeaseExpiresAt > now ? x.LeaseExpiresAt : null)
            })
            .ToListAsync(cancellationToken);
        var countByState = counts.ToDictionary(x => x.State, x => x.Count);
        var pending = counts.SingleOrDefault(x => x.State == BackgroundJobOutboxState.Pending);
        var expiredLeases = counts.Where(x => x.State is BackgroundJobOutboxState.Publishing
            or BackgroundJobOutboxState.Processing).Sum(x => x.Expired);
        var oldestUnfinishedAt = counts.Min(x => x.Oldest);
        double? ageSeconds = oldestUnfinishedAt.HasValue
            ? Math.Max(0, (now - oldestUnfinishedAt.Value).TotalSeconds)
            : null;

        return new BackgroundJobBacklogSnapshot(
            GetCount(BackgroundJobOutboxState.Pending),
            GetCount(BackgroundJobOutboxState.Publishing),
            GetCount(BackgroundJobOutboxState.Published),
            GetCount(BackgroundJobOutboxState.Processing),
            expiredLeases,
            oldestUnfinishedAt,
            ageSeconds)
        {
            DeferredPending = pending?.Deferred ?? 0,
            NextRetryAt = pending?.Next is DateTime next ? DateTime.SpecifyKind(next, DateTimeKind.Utc) : null
        };

        int GetCount(BackgroundJobOutboxState state) =>
            countByState.GetValueOrDefault(state);
    }
}
