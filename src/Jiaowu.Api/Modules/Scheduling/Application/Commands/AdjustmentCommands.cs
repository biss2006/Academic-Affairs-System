using static Jiaowu.Api.Modules.Scheduling.Domain.AdjustmentCalendar;
using Jiaowu.Api.Infrastructure.Notifications;
using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Modules.Scheduling.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed partial class AdjustmentCommands(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    ISchedulingReviewWriter writer,
    IStringLocalizer<SharedResource>? localizer)
{
    private readonly AdjustmentAccess access = new(db, currentUserDataScope);

    internal Task<ScheduleResult> Create(
        CourseAdjustmentRequest request,
        CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => CreateAsync(request, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> CreateAsync(
        CourseAdjustmentRequest request, CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var validation = await ValidateRequestAsync(request, cancellationToken);
        if (validation is not null) return validation;

        var source = RequiresSourceOccurrence(request.Type)
            ? await LoadSourceOccurrenceAsync(
                request.TeachingTaskId,
                request.SourceScheduleEntryId,
                request.SourceWeek,
                cancellationToken)
            : null;
        var hasTarget = request.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup;

        var adj = new CourseAdjustment
        {
            TeachingTaskId = request.TeachingTaskId,
            Type = request.Type,
            ApplicantUserId = userId,
            Reason = request.Reason.Trim(),
            SourceScheduleEntryId = source?.Entry.Id,
            SourceWeek = source?.Week,
            SourceDate = source?.Date,
            SourceStartPeriod = source?.Entry.StartPeriod,
            SourcePeriodCount = source?.Entry.PeriodCount,
            SourceClassroomId = source?.Entry.ClassroomId,
            TargetDate = hasTarget ? request.TargetDate : null,
            DayOfWeek = hasTarget ? ToIsoDayOfWeek(request.TargetDate!.Value.DayOfWeek) : null,
            StartPeriod = hasTarget ? request.StartPeriod : null,
            PeriodCount = hasTarget ? source!.Entry.PeriodCount : null,
            ClassroomId = hasTarget ? request.ClassroomId : null,
            SubstituteTeacherId = request.Type == CourseAdjustmentType.Substitute ? request.SubstituteTeacherId : null,
            CancelWeek = request.Type == CourseAdjustmentType.Cancel
                ? source?.Week
                : null,
            CancelDate = request.Type == CourseAdjustmentType.Cancel
                ? source?.Date
                : null
        };

        if (request.Submit)
        {
            var scheduleProblem = await ValidateScheduleAsync(adj, source, cancellationToken);
            if (scheduleProblem is not null) return ScheduleResult.Conflict(scheduleProblem);
            adj.Status = CourseAdjustmentStatus.Submitted;
            adj.SubmittedAt = DateTime.UtcNow;
        }

        db.CourseAdjustments.Add(adj);
        await db.SaveChangesAsync(cancellationToken);

        if (request.Submit)
        {
            var taskInfo = await db.TeachingTasks
                .Where(x => x.Id == request.TeachingTaskId)
                .Select(x => new { x.Course!.Name, x.Course.CollegeId })
                .FirstOrDefaultAsync(cancellationToken);
            if (taskInfo is not null)
            {
                await NotifyReviewersAsync(adj, taskInfo.Name, taskInfo.CollegeId, cancellationToken);
            }
        }

        return ScheduleResult.Created(adj.Id);
    }

    // ═══════════════ Submit ═══════════════

    internal Task<ScheduleResult> Submit(Guid id, CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => SubmitAsync(id, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> SubmitAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var adj = await db.CourseAdjustments
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x =>
                x.Id == id && x.ApplicantUserId == userId, cancellationToken);
        if (adj is null) return ScheduleResult.Missing();
        if (adj.Status != CourseAdjustmentStatus.Draft)
            return ScheduleResult.Conflict(SharedResourceText.Get("CourseAdjustments.Application.DraftOnlyForSubmit"));

        var validation = await ValidateRequestAsync(
            new CourseAdjustmentRequest(
                adj.TeachingTaskId,
                adj.Type,
                adj.Reason,
                true,
                adj.TargetDate,
                adj.DayOfWeek,
                adj.StartPeriod,
                adj.PeriodCount,
                adj.ClassroomId,
                adj.SubstituteTeacherId,
                adj.CancelWeek,
                adj.CancelDate,
                adj.SourceScheduleEntryId,
                adj.SourceWeek),
            cancellationToken);
        if (validation is not null) return validation;

        var source = await LoadSourceOccurrenceAsync(
            adj.TeachingTaskId, adj.SourceScheduleEntryId, adj.SourceWeek, cancellationToken);
        var scheduleProblem = await ValidateScheduleAsync(adj, source, cancellationToken);
        if (scheduleProblem is not null) return ScheduleResult.Conflict(scheduleProblem);

        adj.Status = CourseAdjustmentStatus.Submitted;
        adj.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var course = adj.TeachingTask!.Course!;
        await NotifyReviewersAsync(adj, course.Name, course.CollegeId, cancellationToken);
        return ScheduleResult.Updated();
    }

    internal Task<ScheduleResult> Approve(Guid id, CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => ApproveAsync(id, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        var adj = await db.CourseAdjustments
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (adj is null) return ScheduleResult.Missing();

        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            adj.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ScheduleResult.Conflict(SharedResourceText.Get("CourseAdjustments.Review.CollegeScopeOnly"));
        if (adj.Status != CourseAdjustmentStatus.Submitted)
            return ScheduleResult.Conflict(SharedResourceText.Get("CourseAdjustments.Review.PendingOnlyApprove"));
        if (adj.TeachingTask!.Status != TeachingTaskStatus.Published)
            return ScheduleResult.Conflict(SharedResourceText.Get("CourseAdjustments.Task.Unavailable"));

        var source = await LoadSourceOccurrenceAsync(
            adj.TeachingTaskId, adj.SourceScheduleEntryId, adj.SourceWeek, cancellationToken);
        var scheduleProblem = await ValidateScheduleAsync(adj, source, cancellationToken);
        if (scheduleProblem is not null)
            return ScheduleResult.Conflict(scheduleProblem);

        writer.Record(adj, true, null);
        await ApplyScheduleChangesAsync(adj, source, cancellationToken);

        // Notify applicant
        db.Notifications.Add(NotificationText.Create(adj.ApplicantUserId,
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.Approved"),
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.ApprovalDetail", TypeLabel(adj.Type), adj.TeachingTask!.Course!.Name),
            "/course-adjustments",
            NotificationCategory.Schedule));

        await db.SaveChangesAsync(cancellationToken);

        if (source is not null)
            await new PublishedTimetableProjectionService(db)
                .RebuildPublishedPlanAsync(source.Entry.SchedulePlanId, cancellationToken);

        var studentUserIds = TeachingTaskRosterQuery
            .ForTask(db, adj.TeachingTaskId)
            .Select(x => x.UserId);
        var teacherUserIds = db.TeachingTaskTeachers
            .Where(x => x.TeachingTaskId == adj.TeachingTaskId)
            .Select(x => x.Teacher!.UserId);
        var affectedUserIds = await studentUserIds.Union(teacherUserIds)
            .Where(uid => uid != null)
            .Where(uid => uid != adj.ApplicantUserId)
            .Select(uid => uid!.Value)
            .ToListAsync(cancellationToken);
        if (affectedUserIds.Count > 0)
        {
            await NotificationService.SendToUserIdsAsync(db, affectedUserIds,
                NotificationText.Resource("Notifications.Templates.CourseAdjustments.CourseChanged"),
                NotificationText.Resource("Notifications.Templates.CourseAdjustments.CourseChangedDetail", adj.TeachingTask.Course.Name, TypeLabel(adj.Type)),
                "/my-timetable", cancellationToken,
                NotificationCategory.Schedule);
        }

        return ScheduleResult.Updated();
    }

    private static NotificationText TypeLabel(CourseAdjustmentType type) => NotificationText.Resource(type switch
    {
        CourseAdjustmentType.Reschedule => "Notifications.Templates.CourseAdjustments.Type.Reschedule",
        CourseAdjustmentType.Cancel => "Notifications.Templates.CourseAdjustments.Type.Cancel",
        CourseAdjustmentType.Makeup => "Notifications.Templates.CourseAdjustments.Type.Makeup",
        CourseAdjustmentType.Substitute => "Notifications.Templates.CourseAdjustments.Type.Substitute",
        _ => "Notifications.Templates.CourseAdjustments.Type.Other"
    });

    internal Task<ScheduleResult> Reject(
        Guid id,
        RejectionRequest request,
        CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => RejectAsync(id, request, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> RejectAsync(
        Guid id, RejectionRequest request, CancellationToken cancellationToken)
    {
        var adj = await db.CourseAdjustments
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (adj is null) return ScheduleResult.Missing();

        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            adj.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ScheduleResult.Conflict(SharedResourceText.Get("CourseAdjustments.Review.CollegeScopeOnly"));
        if (adj.Status != CourseAdjustmentStatus.Submitted)
            return ScheduleResult.Conflict(SharedResourceText.Get("CourseAdjustments.Review.PendingOnlyReturn"));

        writer.Record(adj, false, request.Comment);
        var msg = adj.ReviewComment is not null
            ? NotificationText.Resource("Notifications.Templates.CourseAdjustments.ReturnedDetailWithComment", TypeLabel(adj.Type), adj.ReviewComment)
            : NotificationText.Resource("Notifications.Templates.CourseAdjustments.ReturnedDetail", TypeLabel(adj.Type));
        db.Notifications.Add(NotificationText.Create(adj.ApplicantUserId,
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.Returned", TypeLabel(adj.Type)), msg,
            "/course-adjustments",
            NotificationCategory.Schedule));
        await db.SaveChangesAsync(cancellationToken);
        return ScheduleResult.Updated();
    }

    // ═══════════════ Helpers ═══════════════

    private Task<ScheduleResult> ExecuteChangeAsync(
        Func<Task<ScheduleResult>> change, CancellationToken cancellationToken)
    {
        var attempt = 0;
        return db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            if (attempt++ > 0) db.ChangeTracker.Clear();
            var result = await change();
            if (result.Status is ScheduleStatus.Created or ScheduleStatus.Updated)
                await transaction.CommitAsync(cancellationToken);
            return result;
        }, cancellationToken, IsolationLevel.Serializable);
    }

    private async Task NotifyReviewersAsync(
        CourseAdjustment adjustment, string courseName, Guid collegeId, CancellationToken ct)
    {
        var type = TypeLabel(adjustment.Type);
        var link = $"/course-adjustments?adjustmentId={adjustment.Id}";
        await NotificationService.SendToRoleAsync(db, SystemRoles.CollegeAdmin,
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.NewRequest", type), NotificationText.Resource("Notifications.Templates.CourseAdjustments.NewRequestNeedsReview", courseName, type),
            collegeId, link, ct, NotificationCategory.Schedule);
        await NotificationService.SendToRoleAsync(db, SystemRoles.AcademicAdmin,
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.NewRequest", type), NotificationText.Resource("Notifications.Templates.CourseAdjustments.NewRequestDetail", courseName, type),
            null, link, ct, NotificationCategory.Schedule);
    }
}
