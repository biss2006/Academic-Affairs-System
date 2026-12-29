using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Commands;

internal abstract class AssessmentCommand(AppDbContext context, AssessmentReviewAccess review,
    IStringLocalizer<SharedResource>? resources) : AssessmentAccess(context, review)
{
    protected IStringLocalizer<SharedResource>? localizer { get; } = resources;

    protected async Task QueueAssessmentJobAsync(Guid batchId, CancellationToken token)
    {
        var outbox = await db.BackgroundJobOutboxMessages.FirstOrDefaultAsync(x =>
            x.JobKind == BackgroundJobKind.ComprehensiveAssessmentCalculation && x.JobId == batchId, token);
        if (outbox is null)
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.ComprehensiveAssessmentCalculation, batchId));
        else
        {
            outbox.State = BackgroundJobOutboxState.Pending;
            outbox.CompletedAt = null;
            outbox.ProcessingToken = null;
            outbox.LeaseExpiresAt = null;
            outbox.LastError = null;
            outbox.ProcessingAttempts = 0;
        }
    }
}
