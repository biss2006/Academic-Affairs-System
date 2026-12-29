using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Commands;

internal sealed class CalculationCommands(AppDbContext context, AssessmentReviewAccess review,
    IStringLocalizer<SharedResource>? resources) : AssessmentCommand(context, review, resources)
{
    public async Task<AssessmentResult> QueueLiveCalculation(Guid id, CancellationToken token)
    {
        var batch = await EditableBatches().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        if (!batch.PlanPublishedAt.HasValue || !batch.LiveEstimationEnabled)
            return new Blocked(SharedResourceText.Get("Assessments.LiveCalculation.PublishPlanFirst"));
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return new Blocked(SharedResourceText.Get("Assessments.LiveCalculation.OfficialCalculationInProgress"));
        if (batch.LiveCalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return new Blocked(SharedResourceText.Get("Assessments.LiveCalculation.AlreadyRunning"));
        batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Live;
        batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
        batch.LiveCalculationError = null;
        await QueueAssessmentJobAsync(batch.Id, token);
        await db.SaveChangesAsync(token);
        return new Queued(new { batch.Id, batch.LiveCalculationStatus });
    }

    public async Task<AssessmentResult> QueueCalculation(Guid id, CancellationToken token)
    {
        var batch = await EditableBatches().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        if (batch.Status is ComprehensiveAssessmentBatchStatus.Draft or ComprehensiveAssessmentBatchStatus.Collecting)
            return new Blocked(SharedResourceText.Get("Assessments.Review.EndCollectionFirst"));
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return new Blocked(SharedResourceText.Get("Assessments.Batch.CalculationInProgress"));
        if (batch.LiveCalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return new Blocked(SharedResourceText.Get("Assessments.OfficialResults.WaitForLiveCalculation"));
        if (batch.PlanPublishedAt.HasValue)
        {
            var allDimensionIds = await db.ComprehensiveAssessmentDimensions.AsNoTracking()
                .Where(x => x.ComprehensiveAssessmentSchemeId == batch.ComprehensiveAssessmentSchemeId)
                .Select(x => x.Id).ToListAsync(token);
            var lockedDimensionIds = await db.ComprehensiveAssessmentDimensionLocks.AsNoTracking()
                .Where(x => x.ComprehensiveAssessmentBatchId == id && x.Status == ComprehensiveAssessmentDimensionLockStatus.Locked)
                .Select(x => x.ComprehensiveAssessmentDimensionId).ToListAsync(token);
            if (allDimensionIds.Except(lockedDimensionIds).Any())
                return new Blocked(SharedResourceText.Get("Assessments.OfficialResults.LockAllDimensions"));
        }
        batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Final;
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
        batch.CalculationError = null;
        await QueueAssessmentJobAsync(id, token);
        await db.SaveChangesAsync(token);
        return new Queued(new { batch.Id, batch.CalculationStatus });
    }

    public async Task<AssessmentResult> LockDimension(
        Guid id, Guid dimensionId, LockAssessmentDimensionRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().Include(x => x.Scheme).ThenInclude(x => x!.Dimensions)
            .Include(x => x.DimensionLocks)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        if (!batch.PlanPublishedAt.HasValue)
            return new Blocked(SharedResourceText.Get("Assessments.LockDimension.PublishPlanFirst"));
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return new Blocked(SharedResourceText.Get("Assessments.LockDimension.OfficialCalculationInProgress"));
        if (batch.LiveCalculationStatus != ComprehensiveAssessmentCalculationStatus.Succeeded)
            return new Blocked(SharedResourceText.Get("Assessments.LockDimension.CalculateFirst"));
        if (!batch.Scheme!.Dimensions.Any(x => x.Id == dimensionId))
            return new Invalid(SharedResourceText.Get("Assessments.Dimension.NotInBatchScheme"));

        var dimensionLock = batch.DimensionLocks.FirstOrDefault(x =>
            x.ComprehensiveAssessmentDimensionId == dimensionId);
        if (dimensionLock is null)
        {
            dimensionLock = new ComprehensiveAssessmentDimensionLock
            {
                ComprehensiveAssessmentBatchId = batch.Id,
                ComprehensiveAssessmentDimensionId = dimensionId
            };
            db.ComprehensiveAssessmentDimensionLocks.Add(dimensionLock);
        }
        if (dimensionLock.Status is ComprehensiveAssessmentDimensionLockStatus.Locked or
            ComprehensiveAssessmentDimensionLockStatus.Locking)
            return new Blocked(SharedResourceText.Get("Assessments.Dimension.AlreadyLocked"));

        var rows = await db.ComprehensiveAssessmentLiveResultDetails.AsNoTracking()
            .Where(x => x.Result!.ComprehensiveAssessmentBatchId == id &&
                        x.ComprehensiveAssessmentDimensionId == dimensionId)
            .Select(x => new
            {
                x.Result!.StudentId,
                x.SourceStatus,
                x.RawScore,
                x.Explanation,
                x.SourceSnapshotJson
            }).ToListAsync(token);
        if (rows.Count == 0) return new Blocked(SharedResourceText.Get("Assessments.Dimension.NoLiveDataToLock"));

        var nextVersion = dimensionLock.Version + 1;
        dimensionLock.Status = ComprehensiveAssessmentDimensionLockStatus.Locking;
        dimensionLock.LastError = null;
        foreach (var chunk in rows.Chunk(500))
        {
            db.ComprehensiveAssessmentDimensionSnapshots.AddRange(chunk.Select(row =>
                new ComprehensiveAssessmentDimensionSnapshot
                {
                    DimensionLock = dimensionLock,
                    StudentId = row.StudentId,
                    Version = nextVersion,
                    SourceStatus = row.SourceStatus,
                    RawScore = row.RawScore,
                    Explanation = row.Explanation,
                    SourceSnapshotJson = row.SourceSnapshotJson
                }));
        }
        var now = DateTime.UtcNow;
        dimensionLock.Status = ComprehensiveAssessmentDimensionLockStatus.Locked;
        dimensionLock.Version = nextVersion;
        dimensionLock.DataCutoffAt = request.DataCutoffAt?.UtcDateTime ?? batch.LiveCalculatedAt ?? now;
        dimensionLock.LockedAt = now;
        dimensionLock.LockedByUserId = AssessmentScope.UserId;
        dimensionLock.StudentCount = rows.Count;
        dimensionLock.MissingCount = rows.Count(x => x.SourceStatus == ComprehensiveAssessmentSourceStatus.Missing);
        dimensionLock.ExemptCount = rows.Count(x => x.SourceStatus == ComprehensiveAssessmentSourceStatus.Exempt);
        dimensionLock.UnlockReason = null;
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.NotStarted;
        batch.CalculationError = null;
        await db.SaveChangesAsync(token);
        return new Data(new
        {
            dimensionLock.Id,
            dimensionLock.Status,
            dimensionLock.Version,
            dimensionLock.LockedAt,
            dimensionLock.DataCutoffAt,
            dimensionLock.StudentCount,
            dimensionLock.MissingCount,
            dimensionLock.ExemptCount
        });
    }

    public async Task<AssessmentResult> UnlockDimension(
        Guid id, Guid dimensionId, UnlockAssessmentDimensionRequest request, CancellationToken token)
    {
        var batch = await db.ComprehensiveAssessmentBatches.Include(x => x.DimensionLocks)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        if (batch.CalculationStatus is ComprehensiveAssessmentCalculationStatus.Queued or ComprehensiveAssessmentCalculationStatus.Running)
            return new Blocked(SharedResourceText.Get("Assessments.Unlock.OfficialCalculationInProgress"));
        var dimensionLock = batch.DimensionLocks.FirstOrDefault(x =>
            x.ComprehensiveAssessmentDimensionId == dimensionId);
        if (dimensionLock?.Status != ComprehensiveAssessmentDimensionLockStatus.Locked)
            return new Blocked(SharedResourceText.Get("Assessments.Dimension.NotLocked"));
        dimensionLock.Status = ComprehensiveAssessmentDimensionLockStatus.Live;
        dimensionLock.UnlockReason = request.Reason.Trim();
        dimensionLock.LockedAt = null;
        dimensionLock.LockedByUserId = null;
        dimensionLock.DataCutoffAt = null;
        batch.CalculationStatus = ComprehensiveAssessmentCalculationStatus.NotStarted;
        batch.CalculationError = null;
        if (batch.LiveEstimationEnabled)
        {
            batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Live;
            batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
            batch.LiveCalculationError = null;
            await QueueAssessmentJobAsync(batch.Id, token);
        }
        await db.SaveChangesAsync(token);
        return new Saved();
    }
}
