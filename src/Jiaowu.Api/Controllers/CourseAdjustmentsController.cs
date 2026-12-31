using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Modules.Scheduling.Application.Queries;
using static Jiaowu.Api.Modules.Scheduling.Domain.AdjustmentCalendar;
using Jiaowu.Api.Infrastructure.Notifications;
using System.ComponentModel.DataAnnotations;
using System.Data;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Infrastructure.Scheduling;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/course-adjustments")]
public sealed class CourseAdjustmentsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Applicants =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Teacher;

    private const string Reviewers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private readonly AdjustmentAccess access = new(db, currentUserDataScope);
    private readonly AdjustmentQueries queries = new(db, currentUserDataScope);

    [HttpGet("substitute-teacher-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetSubstituteTeacherOptions(CancellationToken cancellationToken) =>
        Ok(await queries.GetSubstituteTeacherOptions(cancellationToken));

    [HttpGet("task-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetTaskOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetTaskOptions(academicTermId, cancellationToken));

    [HttpGet("tasks/{teachingTaskId:guid}/session-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetSessionOptions(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var result = await queries.GetSessionOptions(teachingTaskId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    // ═══════════════ My adjustments ═══════════════

    [HttpGet("mine")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetMine(
        Guid? academicTermId,
        CourseAdjustmentStatus? status,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("CourseAdjustments.PageSize.Range"));
        if (!CursorToken.TryDecode<AdjustmentQueries.CreatedCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get(localizer, "CourseAdjustments.Cursor.Invalid"));

        return Ok(await queries.GetMine(academicTermId, status, after, pageSize, cancellationToken));
    }

    // ═══════════════ Pending reviews ═══════════════

    [HttpGet("pending-reviews")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> GetPendingReviews(
        Guid? academicTermId,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        Guid? adjustmentId = null)
    {
        if (pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("CourseAdjustments.PageSize.Range"));
        if (!CursorToken.TryDecode<AdjustmentQueries.SubmittedCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get(localizer, "CourseAdjustments.PendingCursor.Invalid"));

        return Ok(await queries.GetPendingReviews(academicTermId, after, pageSize, cancellationToken, adjustmentId));
    }

    // ═══════════════ Detail ═══════════════

    [HttpGet("{id:guid}")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetDetail(Guid id, CancellationToken cancellationToken)
    {
        var result = await queries.GetDetail(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    // ═══════════════ Create ═══════════════

    [HttpPost]
    [Authorize(Roles = Applicants)]
    [ApprovalWindow("CourseAdjustment")]
    public Task<ActionResult> Create(
        CourseAdjustmentRequest request,
        CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => CreateAsync(request, cancellationToken), cancellationToken);

    private async Task<ActionResult> CreateAsync(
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
            if (scheduleProblem is not null) return ConflictProblem(scheduleProblem);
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

        return Created(string.Empty, new { adj.Id });
    }

    // ═══════════════ Submit ═══════════════

    [HttpPost("{id:guid}/submit")]
    [Authorize(Roles = Applicants)]
    [ApprovalWindow("CourseAdjustment")]
    public Task<ActionResult> Submit(Guid id, CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => SubmitAsync(id, cancellationToken), cancellationToken);

    private async Task<ActionResult> SubmitAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var adj = await db.CourseAdjustments
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x =>
                x.Id == id && x.ApplicantUserId == userId, cancellationToken);
        if (adj is null) return NotFound();
        if (adj.Status != CourseAdjustmentStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseAdjustments.Application.DraftOnlyForSubmit"));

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
        if (scheduleProblem is not null) return ConflictProblem(scheduleProblem);

        adj.Status = CourseAdjustmentStatus.Submitted;
        adj.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var course = adj.TeachingTask!.Course!;
        await NotifyReviewersAsync(adj, course.Name, course.CollegeId, cancellationToken);
        return NoContent();
    }

    // ═══════════════ Approve ═══════════════

    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = Reviewers)]
    public Task<ActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => ApproveAsync(id, cancellationToken), cancellationToken);

    private async Task<ActionResult> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        var adj = await db.CourseAdjustments
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (adj is null) return NotFound();

        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            adj.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ConflictProblem(SharedResourceText.Get("CourseAdjustments.Review.CollegeScopeOnly"));
        if (adj.Status != CourseAdjustmentStatus.Submitted)
            return ConflictProblem(SharedResourceText.Get("CourseAdjustments.Review.PendingOnlyApprove"));
        if (adj.TeachingTask!.Status != TeachingTaskStatus.Published)
            return ConflictProblem(SharedResourceText.Get("CourseAdjustments.Task.Unavailable"));

        var source = await LoadSourceOccurrenceAsync(
            adj.TeachingTaskId, adj.SourceScheduleEntryId, adj.SourceWeek, cancellationToken);
        var scheduleProblem = await ValidateScheduleAsync(adj, source, cancellationToken);
        if (scheduleProblem is not null)
            return ConflictProblem(scheduleProblem);

        var writer = new ApprovalReviewWriter(db, currentUserDataScope.Current.UserId);
        writer.Record(adj, true, null);
        await ApplyScheduleChangesAsync(adj, source, cancellationToken);

        // Notify applicant
        writer.Notify(adj.ApplicantUserId,
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.Approved"),
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.ApprovalDetail", TypeLabel(adj.Type), adj.TeachingTask!.Course!.Name),
            "/course-adjustments",
            NotificationCategory.Schedule);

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

        return NoContent();
    }

    private async Task ApplyScheduleChangesAsync(
        CourseAdjustment adj, SourceOccurrence? source, CancellationToken ct)
    {
        switch (adj.Type)
        {
            case CourseAdjustmentType.Reschedule:
                await ExcludeWeekAsync(source!, ct);
                db.ScheduleEntries.Add(CreateTargetEntry(adj, source!));
                break;

            case CourseAdjustmentType.Cancel:
                await ExcludeWeekAsync(source!, ct);
                break;

            case CourseAdjustmentType.Makeup:
                db.ScheduleEntries.Add(CreateTargetEntry(adj, source!));
                break;

            case CourseAdjustmentType.Substitute:
                // Substitute: add substitute teacher to the teaching task
                if (adj.SubstituteTeacherId.HasValue)
                {
                    var alreadyExists = await db.TeachingTaskTeachers
                        .AnyAsync(x =>
                            x.TeachingTaskId == adj.TeachingTaskId &&
                            x.TeacherId == adj.SubstituteTeacherId.Value, ct);
                    if (!alreadyExists)
                    {
                        db.TeachingTaskTeachers.Add(new TeachingTaskTeacher
                        {
                            TeachingTaskId = adj.TeachingTaskId,
                            TeacherId = adj.SubstituteTeacherId.Value,
                            IsPrimary = false
                        });
                    }
                }
                break;
        }
    }

    private static NotificationText TypeLabel(CourseAdjustmentType type) => NotificationText.Resource(type switch
    {
        CourseAdjustmentType.Reschedule => "Notifications.Templates.CourseAdjustments.Type.Reschedule",
        CourseAdjustmentType.Cancel => "Notifications.Templates.CourseAdjustments.Type.Cancel",
        CourseAdjustmentType.Makeup => "Notifications.Templates.CourseAdjustments.Type.Makeup",
        CourseAdjustmentType.Substitute => "Notifications.Templates.CourseAdjustments.Type.Substitute",
        _ => "Notifications.Templates.CourseAdjustments.Type.Other"
    });

    // ═══════════════ Reject ═══════════════

    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = Reviewers)]
    public Task<ActionResult> Reject(
        Guid id,
        RejectionRequest request,
        CancellationToken cancellationToken) =>
        ExecuteChangeAsync(() => RejectAsync(id, request, cancellationToken), cancellationToken);

    private async Task<ActionResult> RejectAsync(
        Guid id, RejectionRequest request, CancellationToken cancellationToken)
    {
        var adj = await db.CourseAdjustments
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (adj is null) return NotFound();

        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.College &&
            adj.TeachingTask!.Course!.CollegeId != scope.RestrictedCollegeId)
            return ConflictProblem(SharedResourceText.Get("CourseAdjustments.Review.CollegeScopeOnly"));
        if (adj.Status != CourseAdjustmentStatus.Submitted)
            return ConflictProblem(SharedResourceText.Get("CourseAdjustments.Review.PendingOnlyReturn"));

        var writer = new ApprovalReviewWriter(db, currentUserDataScope.Current.UserId);
        writer.Record(adj, false, request.Comment);
        var msg = adj.ReviewComment is not null
            ? NotificationText.Resource("Notifications.Templates.CourseAdjustments.ReturnedDetailWithComment", TypeLabel(adj.Type), adj.ReviewComment)
            : NotificationText.Resource("Notifications.Templates.CourseAdjustments.ReturnedDetail", TypeLabel(adj.Type));
        writer.Notify(adj.ApplicantUserId,
            NotificationText.Resource("Notifications.Templates.CourseAdjustments.Returned", TypeLabel(adj.Type)), msg,
            "/course-adjustments",
            NotificationCategory.Schedule);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ═══════════════ Helpers ═══════════════

    private Task<ActionResult> ExecuteChangeAsync(
        Func<Task<ActionResult>> change, CancellationToken cancellationToken)
    {
        var attempt = 0;
        return db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            if (attempt++ > 0) db.ChangeTracker.Clear();
            var result = await change();
            if (result is CreatedResult or NoContentResult)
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

    private async Task<ActionResult?> ValidateRequestAsync(
        CourseAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        var task = await access.AccessibleTeachingTasks().AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == request.TeachingTaskId &&
                x.Status == TeachingTaskStatus.Published,
                cancellationToken);
        if (task is null) return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Task.Unavailable"));
        if (string.IsNullOrWhiteSpace(request.Reason))
            return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Application.ReasonRequired"));

        switch (request.Type)
        {
            case CourseAdjustmentType.Reschedule:
            case CourseAdjustmentType.Makeup:
                if (!request.TargetDate.HasValue)
                    return ValidationProblem(
                        request.Type == CourseAdjustmentType.Reschedule
                            ? SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.RescheduleDateRequired")
                            : SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.MakeupDateRequired"));
                if (!request.StartPeriod.HasValue || request.StartPeriod < 1)
                    return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Schedule.StartPeriodRequired"));
                break;
            case CourseAdjustmentType.Substitute:
                if (!request.SubstituteTeacherId.HasValue)
                    return ValidationProblem(SharedResourceText.Get("CourseAdjustments.SubstituteTeacher.Required"));
                if (!await access.ActiveSubstituteTeachers().AnyAsync(x =>
                        x.Id == request.SubstituteTeacherId, cancellationToken))
                    return ValidationProblem(SharedResourceText.Get("CourseAdjustments.SubstituteTeacher.Unavailable"));
                break;
            case CourseAdjustmentType.Cancel:
                break;
            default:
                return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Application.TypeInvalid"));
        }

        if (RequiresSourceOccurrence(request.Type))
        {
            var source = await LoadSourceOccurrenceAsync(
                request.TeachingTaskId,
                request.SourceScheduleEntryId,
                request.SourceWeek,
                cancellationToken);
            if (source is null)
                return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Schedule.SourceOccurrenceRequired"));

            var duplicate = await db.CourseAdjustments.AsNoTracking().AnyAsync(x =>
                x.SourceScheduleEntryId == source.Entry.Id &&
                x.SourceWeek == source.Week &&
                (x.Status == CourseAdjustmentStatus.Submitted ||
                 x.Status == CourseAdjustmentStatus.Approved),
                cancellationToken);
            if (duplicate)
                return ConflictProblem(SharedResourceText.Get("CourseAdjustments.Schedule.AdjustmentAlreadyExists"));

            if (request.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup &&
                (request.TargetDate < source.Term.StartDate ||
                 request.TargetDate > source.Term.EndDate))
                return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Schedule.DateOutsideTerm"));
        }

        if (request.Type is CourseAdjustmentType.Reschedule or CourseAdjustmentType.Makeup &&
            !await IsAvailableClassroomAsync(request.ClassroomId, cancellationToken))
            return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Room.Unavailable"));

        return null;
    }

    private async Task<string?> ValidateScheduleAsync(
        CourseAdjustment adjustment,
        SourceOccurrence? source,
        CancellationToken cancellationToken)
    {
        if (adjustment.Type == CourseAdjustmentType.Substitute)
            return await access.ActiveSubstituteTeachers().AnyAsync(
                x => x.Id == adjustment.SubstituteTeacherId, cancellationToken)
                ? null : SharedResourceText.Get(localizer, "CourseAdjustments.SubstituteTeacher.Unavailable");
        if (!RequiresSourceOccurrence(adjustment.Type)) return SharedResourceText.Get(localizer, "CourseAdjustments.Application.TypeInvalid");
        if (source is null)
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.SourceOccurrenceNoLongerPublished");

        if (await db.CourseAdjustments.AsNoTracking().AnyAsync(x =>
                x.Id != adjustment.Id && x.SourceScheduleEntryId == source.Entry.Id &&
                x.SourceWeek == source.Week && x.Status == CourseAdjustmentStatus.Approved,
                cancellationToken))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.AdjustmentAlreadyExists");

        if (await db.ExperimentProjects.AsNoTracking().AnyAsync(x =>
                x.ScheduleEntryId == source.Entry.Id &&
                (x.ScheduleWeek == null || x.ScheduleWeek == source.Week), cancellationToken))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.ExperimentLinked");

        if (adjustment.Type == CourseAdjustmentType.Cancel) return null;
        if (!adjustment.TargetDate.HasValue || !adjustment.StartPeriod.HasValue)
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.TargetIncomplete");
        if (adjustment.TargetDate < source.Term.StartDate || adjustment.TargetDate > source.Term.EndDate)
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.DateOutsideTerm");

        var target = CreateTargetEntry(adjustment, source);
        if (!await IsAvailableClassroomAsync(target.ClassroomId, cancellationToken))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Room.Unavailable");

        var periods = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == source.Term.Id)
            .Select(x => new { x.PeriodNumber, x.IsEnabled })
            .ToListAsync(cancellationToken);
        if (target.StartPeriod < 1 || target.StartPeriod + target.PeriodCount - 1 > 30 ||
            (periods.Count > 0 && Enumerable.Range(target.StartPeriod, target.PeriodCount)
                .Any(period => !periods.Any(x => x.PeriodNumber == period && x.IsEnabled))))
            return SharedResourceText.Get(localizer, "CourseAdjustments.Schedule.EnabledPeriodsRequired");

        target.TeachingTask = await db.TeachingTasks.AsNoTracking()
            .Include(x => x.Teachers)
            .Include(x => x.Classes)
            .SingleAsync(x => x.Id == adjustment.TeachingTaskId, cancellationToken);
        var replacesSourceInTargetWeek = adjustment.Type == CourseAdjustmentType.Reschedule &&
            source.Week == target.StartWeek;
        var possibleConflicts = await db.ScheduleEntries.AsNoTracking()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.Classes)
            .Where(x =>
                x.SchedulePlan!.Status == SchedulePlanStatus.Published &&
                x.SchedulePlan.AcademicTermId == source.Term.Id &&
                (!replacesSourceInTargetWeek || x.Id != source.Entry.Id) &&
                x.DayOfWeek == target.DayOfWeek &&
                x.StartWeek <= target.StartWeek &&
                x.EndWeek >= target.StartWeek &&
                x.StartPeriod < target.StartPeriod + target.PeriodCount &&
                target.StartPeriod < x.StartPeriod + x.PeriodCount)
            .ToListAsync(cancellationToken);
        foreach (var existing in possibleConflicts.Where(x =>
                     IncludesWeek(x.WeekPattern, target.StartWeek)))
        {
            var reason = ScheduleConflictDetector.ConflictReasonKey(target, existing);
            if (reason is not null)
            {
                return SharedResourceText.Get(localizer, "Schedules.Entry.TaskConflict",
                    existing.TeachingTask!.Name, SharedResourceText.Get(localizer, reason));
            }
        }

        return null;
    }

    private async Task<bool> IsAvailableClassroomAsync(Guid? classroomId, CancellationToken ct) =>
        classroomId is null || await db.Classrooms.AsNoTracking().AnyAsync(x =>
            x.Id == classroomId && x.IsEnabled && x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal, ct);

    private async Task<SourceOccurrence?> LoadSourceOccurrenceAsync(
        Guid teachingTaskId,
        Guid? scheduleEntryId,
        int? week,
        CancellationToken cancellationToken)
    {
        if (!scheduleEntryId.HasValue || !week.HasValue) return null;
        var entry = await db.ScheduleEntries.AsNoTracking()
            .Include(x => x.TeachingTask)
            .ThenInclude(x => x!.AcademicTerm)
            .FirstOrDefaultAsync(x =>
                x.Id == scheduleEntryId.Value &&
                x.TeachingTaskId == teachingTaskId &&
                x.SchedulePlan!.Status == SchedulePlanStatus.Published,
                cancellationToken);
        if (entry?.TeachingTask?.AcademicTerm is null ||
            week < entry.StartWeek || week > entry.EndWeek ||
            !IncludesWeek(entry.WeekPattern, week.Value))
            return null;
        var date = ResolveDate(
            entry.TeachingTask.AcademicTerm.StartDate,
            week.Value,
            entry.DayOfWeek);
        if (date < entry.TeachingTask.AcademicTerm.StartDate ||
            date > entry.TeachingTask.AcademicTerm.EndDate)
            return null;
        return new SourceOccurrence(
            entry,
            entry.TeachingTask.AcademicTerm,
            week.Value,
            date);
    }

    private async Task ExcludeWeekAsync(SourceOccurrence source, CancellationToken ct)
    {
        var entry = await db.ScheduleEntries.SingleAsync(x => x.Id == source.Entry.Id, ct);
        var week = source.Week;
        var hasEarlierWeeks = HasIncludedWeek(entry.WeekPattern, entry.StartWeek, week - 1);
        var hasLaterWeeks = HasIncludedWeek(entry.WeekPattern, week + 1, entry.EndWeek);
        if (!hasEarlierWeeks && !hasLaterWeeks)
        {
            db.ScheduleEntries.Remove(entry);
            return;
        }
        if (!hasEarlierWeeks)
        {
            entry.StartWeek = week + 1;
            return;
        }

        if (hasLaterWeeks)
        {
            var later = CloneEntry(entry, week + 1, entry.EndWeek);
            db.ScheduleEntries.Add(later);
            var otherAdjustments = await db.CourseAdjustments
                .Where(x => x.SourceScheduleEntryId == entry.Id && x.SourceWeek > week)
                .ToListAsync(ct);
            foreach (var adjustment in otherAdjustments)
                adjustment.SourceScheduleEntryId = later.Id;

            var laterProjects = await db.ExperimentProjects
                .Where(x => x.ScheduleEntryId == entry.Id && x.ScheduleWeek > week)
                .ToListAsync(ct);
            foreach (var project in laterProjects)
                project.ScheduleEntry = later;
        }
        entry.EndWeek = week - 1;
    }

    private static ScheduleEntry CreateTargetEntry(
        CourseAdjustment adjustment, SourceOccurrence source)
    {
        var targetWeek = ResolveWeek(
            source.Term.StartDate,
            adjustment.TargetDate!.Value);
        return new ScheduleEntry
        {
            SchedulePlanId = source.Entry.SchedulePlanId,
            TeachingTaskId = adjustment.TeachingTaskId,
            Kind = source.Entry.Kind,
            ClassroomId = adjustment.ClassroomId ?? source.Entry.ClassroomId,
            DayOfWeek = ToIsoDayOfWeek(adjustment.TargetDate.Value.DayOfWeek),
            StartPeriod = adjustment.StartPeriod!.Value,
            PeriodCount = source.Entry.PeriodCount,
            StartWeek = targetWeek,
            EndWeek = targetWeek,
            WeekPattern = WeekPattern.All,
            Notes = adjustment.Type == CourseAdjustmentType.Reschedule
                ? $"调课（原第 {adjustment.SourceWeek} 周）"
                : $"补课（对应原第 {adjustment.SourceWeek} 周课次）"
        };
    }

    private static ScheduleEntry CloneEntry(
        ScheduleEntry source,
        int startWeek,
        int endWeek) => new()
        {
            SchedulePlanId = source.SchedulePlanId,
            TeachingTaskId = source.TeachingTaskId,
            Kind = source.Kind,
            ClassroomId = source.ClassroomId,
            DayOfWeek = source.DayOfWeek,
            StartPeriod = source.StartPeriod,
            PeriodCount = source.PeriodCount,
            StartWeek = startWeek,
            EndWeek = endWeek,
            WeekPattern = source.WeekPattern,
            Notes = source.Notes
        };

    private static bool RequiresSourceOccurrence(CourseAdjustmentType type) =>
        type is CourseAdjustmentType.Reschedule or
            CourseAdjustmentType.Cancel or
            CourseAdjustmentType.Makeup;

    private sealed record SourceOccurrence(
        ScheduleEntry Entry,
        AcademicTerm Term,
        int Week,
        DateOnly Date);

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "CourseAdjustments.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);

}

// ═══════════════ Request records ═══════════════

public sealed record CourseAdjustmentRequest(
    Guid TeachingTaskId,
    CourseAdjustmentType Type,
    [Required, MaxLength(500)] string Reason,
    bool Submit,
    DateOnly? TargetDate,
    [Range(1, 7)] int? DayOfWeek,
    [Range(1, 30)] int? StartPeriod,
    [Range(1, 6)] int? PeriodCount,
    Guid? ClassroomId,
    Guid? SubstituteTeacherId,
    int? CancelWeek,
    DateOnly? CancelDate,
    Guid? SourceScheduleEntryId = null,
    int? SourceWeek = null);

public sealed record RejectionRequest(
    [MaxLength(500)] string? Comment);
