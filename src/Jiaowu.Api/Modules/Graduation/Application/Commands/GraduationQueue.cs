using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Grades.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

// Enlist in the caller's transaction, including final approval of a grade correction.
internal sealed class GraduationQueue(AppDbContext db) : IGradeCorrectedHandler
{
    public async Task HandleAsync(GradeCorrected change, CancellationToken token)
    {
        var enrollmentYear = change.EnrollmentYear;
        var audits = await db.GraduationAuditBatches.Where(x => x.EnrollmentYear == enrollmentYear &&
            x.Status == GraduationAuditBatchStatus.Draft && x.CalculationStatus != AuditCalculationStatus.Queued &&
            x.CalculationStatus != AuditCalculationStatus.Running).ToListAsync(token);
        var awards = await db.DegreeAwardBatches.Where(x => x.EnrollmentYear == enrollmentYear &&
            x.Status == DegreeAwardBatchStatus.Draft && x.CalculationStatus != AuditCalculationStatus.Queued &&
            x.CalculationStatus != AuditCalculationStatus.Running).ToListAsync(token);
        await EnqueueAsync(audits, awards, change.ReviewerId, token);
    }

    public async Task EnqueueAsync(IReadOnlyList<GraduationAuditBatch> audits,
        IReadOnlyList<DegreeAwardBatch> awards, Guid requestedBy, CancellationToken token)
    {
        foreach (var batch in audits)
        {
            batch.CalculationRequestedByUserId = requestedBy;
            batch.CalculationStatus = AuditCalculationStatus.Queued;
            batch.CalculationError = null;
        }
        foreach (var batch in awards)
        {
            batch.CalculationRequestedByUserId = requestedBy;
            batch.CalculationStatus = AuditCalculationStatus.Queued;
            batch.CalculationError = null;
        }
        await ResetAsync(BackgroundJobKind.GraduationAuditCalculation, audits.Select(x => x.Id).ToArray(), token);
        await ResetAsync(BackgroundJobKind.DegreeAwardCalculation, awards.Select(x => x.Id).ToArray(), token);
    }

    private async Task ResetAsync(BackgroundJobKind kind, Guid[] ids, CancellationToken token)
    {
        if (ids.Length == 0) return;
        var messages = await db.BackgroundJobOutboxMessages.Where(x => x.JobKind == kind && ids.Contains(x.JobId))
            .ToDictionaryAsync(x => x.JobId, token);
        foreach (var id in ids)
        {
            if (!messages.TryGetValue(id, out var message))
            {
                db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(kind, id));
                continue;
            }
            message.State = BackgroundJobOutboxState.Pending;
            message.ProcessingAttempts = message.PublishAttempts = 0;
            message.PublishedAt = message.CompletedAt = message.LeaseExpiresAt = null;
            message.ProcessingToken = null;
            message.LastError = null;
        }
    }
}
