using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Domain;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Commands;

internal sealed class PublicationCommands(AppDbContext context, AssessmentReviewAccess review,
    IStringLocalizer<SharedResource>? resources) : AssessmentCommand(context, review, resources)
{
    public async Task<AssessmentResult> Publicize(Guid id, PublicationRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().Include(x => x.Scheme).Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        if (batch.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return new Blocked(SharedResourceText.Get("Assessments.Results.CalculationIncomplete"));
        if (!AssessmentRules.CanPublicize(batch.Status))
            return new Blocked(SharedResourceText.Get("Assessments.PublicReview.BatchCannotEnter"));
        var now = DateTime.UtcNow;
        batch.Status = ComprehensiveAssessmentBatchStatus.Publicizing;
        batch.PublicityStartsAt = now;
        batch.PublicityEndsAt = now.AddDays(batch.Scheme!.PublicityDays);
        AddPublication(batch, ComprehensiveAssessmentPublicationType.Publicity, request.Note, now);
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    public async Task<AssessmentResult> Publish(Guid id, PublicationRequest request, CancellationToken token)
    {
        var batch = await db.ComprehensiveAssessmentBatches.Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        if (batch.Status != ComprehensiveAssessmentBatchStatus.Publicizing) return new Blocked(SharedResourceText.Get("Assessments.PublicReview.NotStarted"));
        if (batch.CalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return new Blocked(SharedResourceText.Get("Assessments.Publish.RecalculateAndRepublish"));
        if (batch.PublicityEndsAt > DateTime.UtcNow && !request.Force)
            return new Blocked(SharedResourceText.Get("Assessments.Publish.ConfirmEarlyPublication"));
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x => x.ComprehensiveAssessmentBatchId == id && x.Status == ComprehensiveAssessmentAppealStatus.Submitted, token))
            return new Blocked(SharedResourceText.Get("Assessments.Publish.AppealsPending"));
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x =>
                x.ComprehensiveAssessmentBatchId == id &&
                x.Status == ComprehensiveAssessmentAppealStatus.Approved &&
                x.ReviewedAt >= batch.PublicityStartsAt, token))
            return new Blocked(SharedResourceText.Get("Assessments.Publish.AcceptedAppealsRequireRepublish"));
        var now = DateTime.UtcNow;
        var isRevision = batch.PublicationCount > 0;
        batch.Status = ComprehensiveAssessmentBatchStatus.Published;
        batch.PublishedAt = now;
        batch.PublicationCount++;
        AddPublication(batch, isRevision ? ComprehensiveAssessmentPublicationType.Revision : ComprehensiveAssessmentPublicationType.Final, request.Note, now);
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    private void AddPublication(ComprehensiveAssessmentBatch batch, ComprehensiveAssessmentPublicationType type, string? note, DateTime now)
    {
        var publication = new ComprehensiveAssessmentPublication
        {
            ComprehensiveAssessmentBatchId = batch.Id,
            Version = batch.Publications.Count + 1,
            Type = type,
            PublishedByUserId = AssessmentScope.UserId,
            PublishedAt = now,
            Note = note?.Trim()
        };
        db.ComprehensiveAssessmentPublications.Add(publication);
        batch.Publications.Add(publication);
    }
}
