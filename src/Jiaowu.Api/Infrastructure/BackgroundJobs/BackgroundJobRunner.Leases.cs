using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Modules.Examinations.Application;
using System.Text.Json;
using System.Diagnostics;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using Jiaowu.Api.Modules.Dormitories.Application.Queries;
using Jiaowu.Api.Infrastructure.Dormitories;
using Jiaowu.Api.Infrastructure.Assessments;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

public sealed partial class BackgroundJobRunner
{
    private async Task<(
        bool Claimed,
        bool Completed,
        bool AttemptsExceeded,
        TimeSpan RetryAfter)>
        TryClaimAsync(
            BackgroundJobEnvelope message,
            Guid token,
            CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var leaseExpiresAt = now.AddSeconds(options.LeaseSeconds);
        var claimed = await db.BackgroundJobOutboxMessages
            .Where(x =>
                x.Id == message.OutboxMessageId &&
                x.JobKind == message.JobKind &&
                x.JobId == message.JobId &&
                ((x.State == BackgroundJobOutboxState.Pending &&
                  (x.LeaseExpiresAt == null || x.LeaseExpiresAt <= now)) ||
                 x.State == BackgroundJobOutboxState.Publishing ||
                 x.State == BackgroundJobOutboxState.Published ||
                 (x.State == BackgroundJobOutboxState.Processing &&
                  x.LeaseExpiresAt != null &&
                  x.LeaseExpiresAt < now)))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, BackgroundJobOutboxState.Processing)
                    .SetProperty(x => x.ProcessingToken, token)
                    .SetProperty(x => x.LeaseExpiresAt, leaseExpiresAt)
                    .SetProperty(
                        x => x.ProcessingAttempts,
                        x => x.ProcessingAttempts + 1),
                cancellationToken);
        if (claimed == 1)
        {
            var attempts = await db.BackgroundJobOutboxMessages.AsNoTracking()
                .Where(x => x.Id == message.OutboxMessageId)
                .Select(x => x.ProcessingAttempts)
                .SingleAsync(cancellationToken);
            return (
                true,
                false,
                attempts > options.ProcessingAttemptLimit,
                TimeSpan.Zero);
        }

        var current = await db.BackgroundJobOutboxMessages.AsNoTracking()
            .Where(x => x.Id == message.OutboxMessageId)
            .Select(x => new { x.State, x.LeaseExpiresAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (current is null || current.State == BackgroundJobOutboxState.Completed)
            return (false, true, false, TimeSpan.Zero);

        var retryAfter = current.LeaseExpiresAt.HasValue
            ? current.LeaseExpiresAt.Value - now
            : TimeSpan.FromSeconds(2);
        retryAfter = TimeSpan.FromSeconds(Math.Clamp(
            retryAfter.TotalSeconds,
            1,
            options.LeaseSeconds));
        return (false, false, false, retryAfter);
    }

    private async Task RunHeartbeatAsync(
        Guid outboxMessageId,
        Guid token,
        CancellationToken cancellationToken)
    {
        var intervalSeconds = Math.Max(5, options.LeaseSeconds / 3);
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), cancellationToken);
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.BackgroundJobOutboxMessages
                .Where(x =>
                    x.Id == outboxMessageId &&
                    x.State == BackgroundJobOutboxState.Processing &&
                    x.ProcessingToken == token)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(
                        x => x.LeaseExpiresAt,
                        DateTime.UtcNow.AddSeconds(options.LeaseSeconds)),
                    cancellationToken);
        }
    }

    private async Task MarkCompletedAsync(
        Guid outboxMessageId,
        Guid token,
        CancellationToken cancellationToken,
        bool clearError = true)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.BackgroundJobOutboxMessages
            .Where(x =>
                x.Id == outboxMessageId &&
                x.State == BackgroundJobOutboxState.Processing &&
                x.ProcessingToken == token)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, BackgroundJobOutboxState.Completed)
                    .SetProperty(x => x.CompletedAt, DateTime.UtcNow)
                    .SetProperty(x => x.ProcessingToken, (Guid?)null)
                    .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null)
                    .SetProperty(x => x.LastError, x => clearError ? null : x.LastError),
                cancellationToken);
    }

    private async Task ReleaseForRetryAsync(
        Guid outboxMessageId,
        Guid token,
        Exception exception,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = exception.GetBaseException().Message;
        if (message.Length > 2000)
            message = message[..2000];
        DateTime? retryAt = transport.IsDurable ? null : DateTime.UtcNow + ProcessingRetryDelay;
        var state = transport.IsDurable
            ? BackgroundJobOutboxState.Published
            : BackgroundJobOutboxState.Pending;
        await db.BackgroundJobOutboxMessages
            .Where(x =>
                x.Id == outboxMessageId &&
                x.State == BackgroundJobOutboxState.Processing &&
                x.ProcessingToken == token)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.State, state)
                    .SetProperty(x => x.ProcessingToken, (Guid?)null)
                    .SetProperty(x => x.LeaseExpiresAt, retryAt)
                    .SetProperty(x => x.LastError, message),
                cancellationToken);
    }
}
