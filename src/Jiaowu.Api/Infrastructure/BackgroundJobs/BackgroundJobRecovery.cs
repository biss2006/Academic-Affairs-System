using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

internal static class BackgroundJobRecovery
{
    internal static Task<int> RecoverExpiredAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        // An expired lease does not prove delivery, even on a durable transport.
        return db.BackgroundJobOutboxMessages
            .Where(x =>
                (x.State == BackgroundJobOutboxState.Publishing ||
                 x.State == BackgroundJobOutboxState.Processing) &&
                x.LeaseExpiresAt != null &&
                x.LeaseExpiresAt < now)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, BackgroundJobOutboxState.Pending)
                    .SetProperty(x => x.ProcessingToken, (Guid?)null)
                    .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null),
                cancellationToken);
    }

}
