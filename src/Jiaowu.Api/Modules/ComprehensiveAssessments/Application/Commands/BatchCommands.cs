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

internal sealed class BatchCommands(AppDbContext context, AssessmentReviewAccess review,
    IStringLocalizer<SharedResource>? resources) : AssessmentCommand(context, review, resources)
{
    public async Task<AssessmentResult> CreateBatch(ComprehensiveAssessmentBatchRequest request, CancellationToken token)
    {
        var scheme = await ScopedSchemes().AsNoTracking().Include(x => x.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == request.SchemeId, token);
        if (scheme is null) return new Missing(SharedResourceText.Get("ComprehensiveAssessments.Messages.PlanUnavailable"));
        if (scheme.Status != ComprehensiveAssessmentSchemeStatus.Published) return new Blocked(SharedResourceText.Get("Assessments.Scheme.MustBePublished"));
        var collegeId = AssessmentScope.Scope == DataScope.College
            ? AssessmentScope.CollegeId : request.CollegeId ?? scheme.CollegeId;
        if (scheme.CollegeId.HasValue && collegeId != scheme.CollegeId) return new Invalid(SharedResourceText.Get("Assessments.Batch.CollegeMustMatchScheme"));
        if (request.AcademicTermId.HasValue && !await db.AcademicTerms.AnyAsync(x => x.Id == request.AcademicTermId, token))
            return new Invalid(SharedResourceText.Get("Assessments.Term.NotFound"));
        var scheduleError = ValidateSchedule(request.ScheduleNodes ?? []);
        if (scheduleError is not null) return new Invalid(scheduleError);
        if (request.DimensionLocks?.GroupBy(x => x.DimensionId).Any(x => x.Count() > 1) == true ||
            request.DimensionLocks?.Any(x => scheme.Dimensions.All(d => d.Id != x.DimensionId)) == true)
            return new Invalid(SharedResourceText.Get("Assessments.LockPlan.InvalidDimensions"));
        var batch = new ComprehensiveAssessmentBatch
        {
            ComprehensiveAssessmentSchemeId = scheme.Id,
            Name = request.Name.Trim(),
            AcademicYear = request.AcademicYear.Trim(),
            AcademicTermId = request.AcademicTermId,
            CollegeId = collegeId,
            Notes = request.Notes?.Trim(),
            CreatedByUserId = AssessmentScope.UserId,
            LiveEstimationEnabled = request.LiveEstimationEnabled
        };
        foreach (var node in request.ScheduleNodes ?? [])
        {
            if (batch.ScheduleNodes.Any(x => x.NodeType == node.NodeType))
                return new Invalid(SharedResourceText.Get(localizer, "Assessments.Schedule.DuplicateNodeType", node.NodeType));
            batch.ScheduleNodes.Add(new ComprehensiveAssessmentScheduleNode
            {
                NodeType = node.NodeType,
                ScheduledAt = node.ScheduledAt.UtcDateTime,
                ExecutionMode = node.ExecutionMode,
                Note = node.Note?.Trim()
            });
        }
        foreach (var dimension in scheme.Dimensions.OrderBy(x => x.SortOrder))
        {
            var plan = request.DimensionLocks?.FirstOrDefault(x => x.DimensionId == dimension.Id);
            batch.DimensionLocks.Add(new ComprehensiveAssessmentDimensionLock
            {
                ComprehensiveAssessmentDimensionId = dimension.Id,
                PlannedLockAt = plan?.PlannedLockAt?.UtcDateTime
            });
        }
        db.ComprehensiveAssessmentBatches.Add(batch);
        await db.SaveChangesAsync(token);
        return new Added(new { batch.Id });
    }

    public async Task<AssessmentResult> ChangeBatchStatus(Guid id, ChangeAssessmentBatchStatusRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        var allowed = AssessmentRules.CanTransition(batch.Status, request.Status);
        if (!allowed) return new Blocked(SharedResourceText.Get("Assessments.Batch.InvalidTransition"));
        batch.Status = request.Status;
        if (request.Status == ComprehensiveAssessmentBatchStatus.Collecting)
        {
            batch.PlanPublishedAt ??= DateTime.UtcNow;
            var planNode = await db.ComprehensiveAssessmentScheduleNodes.FirstOrDefaultAsync(x =>
                x.ComprehensiveAssessmentBatchId == id &&
                x.NodeType == ComprehensiveAssessmentScheduleNodeType.PlanPublish, token);
            if (planNode is not null)
            {
                planNode.Status = ComprehensiveAssessmentScheduleNodeStatus.Completed;
                planNode.CompletedAt = DateTime.UtcNow;
                planNode.CompletedByUserId = AssessmentScope.UserId;
            }
            if (batch.LiveEstimationEnabled)
            {
                batch.PendingCalculationMode = ComprehensiveAssessmentCalculationMode.Live;
                batch.LiveCalculationStatus = ComprehensiveAssessmentCalculationStatus.Queued;
                await QueueAssessmentJobAsync(batch.Id, token);
            }
        }
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    public async Task<AssessmentResult> UpdateSchedule(Guid id, ComprehensiveAssessmentScheduleRequest request, CancellationToken token)
    {
        var batch = await EditableBatches().Include(x => x.ScheduleNodes).Include(x => x.DimensionLocks)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return new Missing();
        var scheduleError = ValidateSchedule(request.Nodes);
        if (scheduleError is not null) return new Invalid(scheduleError);
        if (request.DimensionLocks.GroupBy(x => x.DimensionId).Any(x => x.Count() > 1))
            return new Invalid(SharedResourceText.Get("Assessments.LockPlan.OneTimePerDimension"));
        var now = DateTime.UtcNow;
        foreach (var input in request.Nodes)
        {
            var node = batch.ScheduleNodes.FirstOrDefault(x => x.NodeType == input.NodeType);
            if (node is not null && node.Status == ComprehensiveAssessmentScheduleNodeStatus.Completed)
                continue;
            if (batch.PlanPublishedAt.HasValue && input.ScheduledAt.UtcDateTime <= now &&
                (node is null || node.ScheduledAt != input.ScheduledAt.UtcDateTime))
                return new Blocked(SharedResourceText.Get("Assessments.Schedule.FutureNodesOnly"));
            if (node is null)
            {
                node = new ComprehensiveAssessmentScheduleNode
                {
                    ComprehensiveAssessmentBatchId = batch.Id,
                    NodeType = input.NodeType,
                    ScheduledAt = input.ScheduledAt.UtcDateTime
                };
                db.ComprehensiveAssessmentScheduleNodes.Add(node);
            }
            node.ScheduledAt = input.ScheduledAt.UtcDateTime;
            node.ExecutionMode = input.ExecutionMode;
            node.Note = input.Note?.Trim();
        }
        foreach (var input in request.DimensionLocks)
        {
            var item = batch.DimensionLocks.FirstOrDefault(x => x.ComprehensiveAssessmentDimensionId == input.DimensionId);
            if (item is null) return new Invalid(SharedResourceText.Get("Assessments.LockPlan.DimensionOutsideBatch"));
            if (item.Status == ComprehensiveAssessmentDimensionLockStatus.Locked) continue;
            if (batch.PlanPublishedAt.HasValue && input.PlannedLockAt?.UtcDateTime <= now &&
                item.PlannedLockAt != input.PlannedLockAt?.UtcDateTime)
                return new Blocked(SharedResourceText.Get("Assessments.LockPlan.FutureLocksOnly"));
            item.PlannedLockAt = input.PlannedLockAt?.UtcDateTime;
        }
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    private string? ValidateSchedule(
        IReadOnlyList<ComprehensiveAssessmentScheduleNodeRequest> nodes)
    {
        if (nodes.GroupBy(x => x.NodeType).Any(x => x.Count() > 1))
            return SharedResourceText.Get(localizer, "Assessments.Schedule.DuplicateNodeType");
        var ordered = nodes.OrderBy(x => x.NodeType).ToArray();
        for (var index = 1; index < ordered.Length; index++)
        {
            if (ordered[index].ScheduledAt < ordered[index - 1].ScheduledAt)
                return SharedResourceText.Get(localizer, "Assessments.Schedule.InvalidOrder");
        }
        return null;
    }
}
