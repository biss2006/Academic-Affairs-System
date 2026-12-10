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
    private static readonly IReadOnlyDictionary<string, string> CourseAdjustmentsErrorKeys = new Dictionary<string, string>
    {
        ["每批条数应在 1 至 100 之间。"] = "CourseAdjustments.PageSize.Range",
        ["调停课申请游标无效。"] = "CourseAdjustments.Cursor.Invalid",
        ["待审核调停课游标无效。"] = "CourseAdjustments.PendingCursor.Invalid",
        ["只有草稿可以提交。"] = "CourseAdjustments.Application.DraftOnlyForSubmit",
        ["只能审核本学院课程的调停课申请。"] = "CourseAdjustments.Review.CollegeScopeOnly",
        ["只有待审核的申请可以审批。"] = "CourseAdjustments.Review.PendingOnlyApprove",
        ["只有待审核的申请可以退回。"] = "CourseAdjustments.Review.PendingOnlyReturn",
        ["教学班不存在或未发布。"] = "CourseAdjustments.Task.Unavailable",
        ["请选择起始节次。"] = "CourseAdjustments.Schedule.StartPeriodRequired",
        ["请选择代课教师。"] = "CourseAdjustments.SubstituteTeacher.Required",
        ["代课教师不存在或已离职。"] = "CourseAdjustments.SubstituteTeacher.Unavailable",
        ["请选择当前已发布课表中的具体原课次。"] = "CourseAdjustments.Schedule.SourceOccurrenceRequired",
        ["该课次已有待审核或已通过的调停课记录。"] = "CourseAdjustments.Schedule.AdjustmentAlreadyExists",
        ["目标日期必须在本学期起止日期内。"] = "CourseAdjustments.Schedule.DateOutsideTerm",
        ["目标教室不存在、已停用或正在维修。"] = "CourseAdjustments.Room.Unavailable",
        ["原课次已不在当前发布课表中，请退回后重新选择。"] = "CourseAdjustments.Schedule.SourceOccurrenceNoLongerPublished",
        ["目标上课日期或节次不完整。"] = "CourseAdjustments.Schedule.TargetIncomplete",
        ["请填写申请原因。"] = "CourseAdjustments.Application.ReasonRequired",
        ["请选择有效的调停课类型。"] = "CourseAdjustments.Application.TypeInvalid",
        ["请选择调课后的日期。"] = "CourseAdjustments.Schedule.RescheduleDateRequired",
        ["请选择补课日期。"] = "CourseAdjustments.Schedule.MakeupDateRequired",
        ["该课次已关联实验项目，请通过实验教学流程处理。"] = "CourseAdjustments.Schedule.ExperimentLinked",
        ["目标时间必须覆盖连续且启用的节次。"] = "CourseAdjustments.Schedule.EnabledPeriodsRequired",
    };

    private const string Applicants =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Teacher;

    private const string Reviewers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    [HttpGet("substitute-teacher-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetSubstituteTeacherOptions(CancellationToken cancellationToken) =>
        Ok(await ActiveSubstituteTeachers()
            .OrderBy(x => x.Name)
            .ThenBy(x => x.TeacherNumber)
            .Select(x => new { x.Id, x.Name, x.TeacherNumber })
            .ToListAsync(cancellationToken));

    [HttpGet("task-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetTaskOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = AccessibleTeachingTasks().AsNoTracking()
            .Where(x => x.Status == TeachingTaskStatus.Published);
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);

        return Ok(await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                ClassNames = x.Classes
                    .OrderBy(item => item.AdministrativeClass!.Code)
                    .Select(item => item.AdministrativeClass!.Name)
            })
            .ToListAsync(cancellationToken));
    }

    [HttpGet("tasks/{teachingTaskId:guid}/session-options")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetSessionOptions(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var task = await AccessibleTeachingTasks().AsNoTracking()
            .Where(x =>
                x.Id == teachingTaskId &&
                x.Status == TeachingTaskStatus.Published)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                CourseName = x.Course!.Name,
                x.AcademicTermId,
                TermStartDate = x.AcademicTerm!.StartDate,
                TermEndDate = x.AcademicTerm.EndDate
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (task is null) return NotFound();

        var entries = await db.ScheduleEntries.AsNoTracking()
            .Where(x =>
                x.TeachingTaskId == teachingTaskId &&
                x.SchedulePlan!.Status == SchedulePlanStatus.Published)
            .OrderBy(x => x.DayOfWeek)
            .ThenBy(x => x.StartPeriod)
            .Select(x => new
            {
                x.Id,
                x.DayOfWeek,
                x.StartPeriod,
                x.PeriodCount,
                x.StartWeek,
                x.EndWeek,
                x.WeekPattern,
                x.ClassroomId,
                ClassroomName = x.Classroom != null ? x.Classroom.Name : null,
                BuildingName = x.Classroom != null ? x.Classroom.Building!.Name : null
            })
            .ToListAsync(cancellationToken);

        var occupied = await db.CourseAdjustments.AsNoTracking()
            .Where(x =>
                x.TeachingTaskId == teachingTaskId &&
                x.SourceScheduleEntryId != null &&
                x.SourceWeek != null &&
                (x.Status == CourseAdjustmentStatus.Submitted ||
                 x.Status == CourseAdjustmentStatus.Approved))
            .Select(x => new { x.SourceScheduleEntryId, x.SourceWeek })
            .ToListAsync(cancellationToken);
        var occupiedOccurrences = occupied
            .Select(x => (x.SourceScheduleEntryId!.Value, x.SourceWeek!.Value))
            .ToHashSet();

        var sessions = entries
            .SelectMany(entry => Enumerable.Range(
                    entry.StartWeek,
                    entry.EndWeek - entry.StartWeek + 1)
                .Where(week => IncludesWeek(entry.WeekPattern, week))
                .Select(week => new
                {
                    ScheduleEntryId = entry.Id,
                    Week = week,
                    Date = ResolveDate(task.TermStartDate, week, entry.DayOfWeek),
                    entry.DayOfWeek,
                    entry.StartPeriod,
                    entry.PeriodCount,
                    entry.ClassroomId,
                    entry.ClassroomName,
                    entry.BuildingName,
                    HasExistingAdjustment = occupiedOccurrences.Contains((entry.Id, week))
                }))
            .Where(x => x.Date >= task.TermStartDate && x.Date <= task.TermEndDate)
            .OrderBy(x => x.Date)
            .ThenBy(x => x.StartPeriod)
            .ToList();

        var classrooms = await db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled && x.AvailabilityStatus == ClassroomAvailabilityStatus.Normal)
            .OrderBy(x => x.Building!.Campus!.SortOrder)
            .ThenBy(x => x.Building!.SortOrder)
            .ThenBy(x => x.SortOrder)
            .Select(x => new
            {
                x.Id,
                x.Name,
                BuildingName = x.Building!.Name,
                CampusName = x.Building.Campus!.Name,
                x.Capacity
            })
            .ToListAsync(cancellationToken);
        var periods = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == task.AcademicTermId)
            .OrderBy(x => x.PeriodNumber)
            .Select(x => new
            {
                x.PeriodNumber,
                x.Name,
                x.IsEnabled,
                StartsAt = x.StartsAt.ToString("HH:mm"),
                EndsAt = x.EndsAt.ToString("HH:mm")
            })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            Task = task,
            Sessions = sessions,
            Classrooms = classrooms,
            HasConfiguredPeriods = periods.Count > 0,
            Periods = periods.Where(x => x.IsEnabled)
        });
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
        if (!CursorToken.TryDecode<CreatedCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get(localizer, "CourseAdjustments.Cursor.Invalid"));

        var userId = currentUserDataScope.Current.UserId;
        var source = db.CourseAdjustments.AsNoTracking()
            .Where(x => x.ApplicantUserId == userId);
        if (academicTermId.HasValue)
            source = source.Where(x =>
                x.TeachingTask!.AcademicTermId == academicTermId);
        if (status.HasValue)
            source = source.Where(x => x.Status == status);

        if (after is not null)
        {
            source = source.Where(x => x.CreatedAt < after.CreatedAt ||
                x.CreatedAt == after.CreatedAt && x.Id.CompareTo(after.Id) < 0);
        }
        var keys = await source
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new { x.Id, x.CreatedAt })
            .ToListAsync(cancellationToken);
        var hasMore = keys.Count > pageSize;
        var pageIds = keys.Take(pageSize).Select(x => x.Id).ToArray();
        var items = await source.WhereIn(pageIds, x => x.Id)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(AdjustmentProjection()).ToListAsync(cancellationToken);
        var last = keys.Take(pageSize).LastOrDefault();
        return Ok(new CursorPagedResult<object>(items,
            hasMore && last is not null
                ? CursorToken.Encode(new CreatedCursor(last.CreatedAt, last.Id)) : null,
            hasMore, pageSize));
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
        if (!CursorToken.TryDecode<SubmittedCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get(localizer, "CourseAdjustments.PendingCursor.Invalid"));

        var scope = currentUserDataScope.Current;
        var source = db.CourseAdjustments.AsNoTracking()
            .Where(x => x.Status == CourseAdjustmentStatus.Submitted);
        if (scope.Scope == DataScope.College)
            source = source.Where(x =>
                x.TeachingTask!.Course!.CollegeId == scope.RestrictedCollegeId);
        if (adjustmentId.HasValue)
            source = source.Where(x => x.Id == adjustmentId.Value);
        else if (academicTermId.HasValue)
            source = source.Where(x =>
                x.TeachingTask!.AcademicTermId == academicTermId);

        if (after is not null)
        {
            source = source.Where(x => x.SubmittedAt!.Value < after.SubmittedAt ||
                x.SubmittedAt == after.SubmittedAt && x.Id.CompareTo(after.Id) < 0);
        }
        var keys = await source
            .OrderByDescending(x => x.SubmittedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new { x.Id, SubmittedAt = x.SubmittedAt!.Value })
            .ToListAsync(cancellationToken);
        var hasMore = keys.Count > pageSize;
        var pageIds = keys.Take(pageSize).Select(x => x.Id).ToArray();
        var items = await source.WhereIn(pageIds, x => x.Id)
            .OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id)
            .Select(AdjustmentProjection()).ToListAsync(cancellationToken);
        var last = keys.Take(pageSize).LastOrDefault();
        return Ok(new CursorPagedResult<object>(items,
            hasMore && last is not null
                ? CursorToken.Encode(new SubmittedCursor(last.SubmittedAt, last.Id)) : null,
            hasMore, pageSize));
    }

    private sealed record CreatedCursor(DateTime CreatedAt, Guid Id);
    private sealed record SubmittedCursor(DateTime SubmittedAt, Guid Id);

    // ═══════════════ Detail ═══════════════

    [HttpGet("{id:guid}")]
    [Authorize(Roles = Applicants)]
    public async Task<ActionResult> GetDetail(Guid id, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var canReview = scope.IsInRole(SystemRoles.SuperAdmin) ||
            scope.IsInRole(SystemRoles.AcademicAdmin) ||
            scope.IsInRole(SystemRoles.CollegeAdmin);
        var adj = await db.CourseAdjustments.AsNoTracking()
            .Where(x => x.Id == id && (x.ApplicantUserId == scope.UserId ||
                canReview && (scope.Scope == DataScope.All ||
                    scope.Scope == DataScope.College && x.TeachingTask!.Course!.CollegeId == scope.RestrictedCollegeId)))
            .Select(AdjustmentProjection())
            .FirstOrDefaultAsync(cancellationToken);
        return adj is null ? NotFound() : Ok(adj);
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

        adj.Status = CourseAdjustmentStatus.Approved;
        adj.ReviewedAt = DateTime.UtcNow;
        adj.ReviewedByUserId = currentUserDataScope.Current.UserId;

        // Apply schedule changes
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "CourseAdjustment", ApprovalId = adj.Id, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = adj.ReviewedAt.Value, Approved = true });
        await ApplyScheduleChangesAsync(adj, source, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        if (source is not null)
            await new PublishedTimetableProjectionService(db)
                .RebuildPublishedPlanAsync(source.Entry.SchedulePlanId, cancellationToken);

        // Notify applicant
        await NotificationService.SendAsync(db, adj.ApplicantUserId,
            SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.Approved"),
            SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.ApprovalDetail", TypeLabel(adj.Type), adj.TeachingTask!.Course!.Name),
            "/course-adjustments", cancellationToken,
            NotificationCategory.Schedule);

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
                SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.CourseChanged"),
                SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.CourseChangedDetail", adj.TeachingTask.Course.Name, TypeLabel(adj.Type)),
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

    private static string TypeLabel(CourseAdjustmentType type) => type switch
    {
        CourseAdjustmentType.Reschedule => "调课",
        CourseAdjustmentType.Cancel => "停课",
        CourseAdjustmentType.Makeup => "补课",
        CourseAdjustmentType.Substitute => "代课",
        _ => "调停课"
    };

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

        adj.Status = CourseAdjustmentStatus.Rejected;
        adj.ReviewComment = request.Comment?.Trim();
        adj.ReviewedAt = DateTime.UtcNow;
        adj.ReviewedByUserId = currentUserDataScope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "CourseAdjustment", ApprovalId = adj.Id, ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = adj.ReviewedAt.Value, Approved = false, Comment = adj.ReviewComment });
        await db.SaveChangesAsync(cancellationToken);

        var msg = adj.ReviewComment is not null
            ? $"您的{TypeLabel(adj.Type)}申请已退回。审核意见：{adj.ReviewComment}"
            : $"您的{TypeLabel(adj.Type)}申请已退回。";
        await NotificationService.SendAsync(db, adj.ApplicantUserId,
            SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.Returned", TypeLabel(adj.Type)), msg,
            "/course-adjustments", cancellationToken,
            NotificationCategory.Schedule);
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
            SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.NewRequest", type), SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.NewRequestNeedsReview", courseName, type),
            collegeId, link, ct, NotificationCategory.Schedule);
        await NotificationService.SendToRoleAsync(db, SystemRoles.AcademicAdmin,
            SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.NewRequest", type), SharedResourceText.GetDefault("Notifications.Templates.CourseAdjustments.NewRequestDetail", courseName, type),
            null, link, ct, NotificationCategory.Schedule);
    }

    private IQueryable<Teacher> ActiveSubstituteTeachers() =>
        db.Teachers.AsNoTracking().Where(x => x.Status == TeacherStatus.Active && !x.IsArchived);

    private async Task<ActionResult?> ValidateRequestAsync(
        CourseAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        var task = await AccessibleTeachingTasks().AsNoTracking()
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
                            ? "请选择调课后的日期。"
                            : "请选择补课日期。");
                if (!request.StartPeriod.HasValue || request.StartPeriod < 1)
                    return ValidationProblem(SharedResourceText.Get("CourseAdjustments.Schedule.StartPeriodRequired"));
                break;
            case CourseAdjustmentType.Substitute:
                if (!request.SubstituteTeacherId.HasValue)
                    return ValidationProblem(SharedResourceText.Get("CourseAdjustments.SubstituteTeacher.Required"));
                if (!await ActiveSubstituteTeachers().AnyAsync(x =>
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
            return await ActiveSubstituteTeachers().AnyAsync(
                x => x.Id == adjustment.SubstituteTeacherId, cancellationToken)
                ? null : "代课教师不存在或已离职。";
        if (!RequiresSourceOccurrence(adjustment.Type)) return "请选择有效的调停课类型。";
        if (source is null)
            return "原课次已不在当前发布课表中，请退回后重新选择。";

        if (await db.CourseAdjustments.AsNoTracking().AnyAsync(x =>
                x.Id != adjustment.Id && x.SourceScheduleEntryId == source.Entry.Id &&
                x.SourceWeek == source.Week && x.Status == CourseAdjustmentStatus.Approved,
                cancellationToken))
            return "该课次已有待审核或已通过的调停课记录。";

        if (await db.ExperimentProjects.AsNoTracking().AnyAsync(x =>
                x.ScheduleEntryId == source.Entry.Id &&
                (x.ScheduleWeek == null || x.ScheduleWeek == source.Week), cancellationToken))
            return "该课次已关联实验项目，请通过实验教学流程处理。";

        if (adjustment.Type == CourseAdjustmentType.Cancel) return null;
        if (!adjustment.TargetDate.HasValue || !adjustment.StartPeriod.HasValue)
            return "目标上课日期或节次不完整。";
        if (adjustment.TargetDate < source.Term.StartDate || adjustment.TargetDate > source.Term.EndDate)
            return "目标日期必须在本学期起止日期内。";

        var target = CreateTargetEntry(adjustment, source);
        if (!await IsAvailableClassroomAsync(target.ClassroomId, cancellationToken))
            return "目标教室不存在、已停用或正在维修。";

        var periods = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == source.Term.Id)
            .Select(x => new { x.PeriodNumber, x.IsEnabled })
            .ToListAsync(cancellationToken);
        if (target.StartPeriod < 1 || target.StartPeriod + target.PeriodCount - 1 > 30 ||
            (periods.Count > 0 && Enumerable.Range(target.StartPeriod, target.PeriodCount)
                .Any(period => !periods.Any(x => x.PeriodNumber == period && x.IsEnabled))))
            return "目标时间必须覆盖连续且启用的节次。";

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
            var reason = ScheduleConflictDetector.ConflictReason(target, existing);
            if (reason is not null)
            {
                var reasonKey = reason switch
                {
                    "教室" => "Schedules.Conflict.Classroom",
                    "教师" => "Schedules.Conflict.Teacher",
                    _ => "Schedules.Conflict.AdministrativeClass"
                };
                return SharedResourceText.Get(localizer, "Schedules.Entry.TaskConflict",
                    existing.TeachingTask!.Name, SharedResourceText.Get(localizer, reasonKey));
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

    private static bool IncludesWeek(WeekPattern pattern, int week) =>
        pattern == WeekPattern.All ||
        pattern == WeekPattern.Odd && week % 2 == 1 ||
        pattern == WeekPattern.Even && week % 2 == 0;

    private static bool HasIncludedWeek(WeekPattern pattern, int startWeek, int endWeek) =>
        Enumerable.Range(startWeek, endWeek - startWeek + 1)
            .Any(week => IncludesWeek(pattern, week));

    private static DateOnly ResolveDate(DateOnly termStartDate, int week, int dayOfWeek)
    {
        var startDay = (int)termStartDate.DayOfWeek;
        var daysSinceMonday = (startDay + 6) % 7;
        var firstWeekMonday = termStartDate.AddDays(-daysSinceMonday);
        return firstWeekMonday.AddDays((week - 1) * 7 + dayOfWeek - 1);
    }

    private static int ResolveWeek(DateOnly termStartDate, DateOnly date)
    {
        var startDay = (int)termStartDate.DayOfWeek;
        var daysSinceMonday = (startDay + 6) % 7;
        var firstWeekMonday = termStartDate.AddDays(-daysSinceMonday);
        return (date.DayNumber - firstWeekMonday.DayNumber) / 7 + 1;
    }

    private static int ToIsoDayOfWeek(DayOfWeek dayOfWeek) =>
        dayOfWeek == System.DayOfWeek.Sunday ? 7 : (int)dayOfWeek;

    private IQueryable<TeachingTask> AccessibleTeachingTasks()
    {
        var source = db.TeachingTasks.AsQueryable();
        var scope = currentUserDataScope.Current;
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x =>
                x.Course!.CollegeId == scope.RestrictedCollegeId);
        if (scope.IsInRole(SystemRoles.Teacher))
            return source.Where(x =>
                x.Teachers.Any(item => item.Teacher!.UserId == scope.UserId));
        return source.Where(_ => false);
    }

    private System.Linq.Expressions.Expression<
        Func<CourseAdjustment, object>> AdjustmentProjection() => x => new
        {
            x.Id,
            x.TeachingTaskId,
            x.TeachingTask!.TaskNumber,
            TaskName = x.TeachingTask.Name,
            CourseCode = x.TeachingTask.Course!.Code,
            CourseName = x.TeachingTask.Course.Name,
            CollegeName = x.TeachingTask.Course.College!.Name,
            TeacherNames = x.TeachingTask.Teachers
            .OrderByDescending(t => t.IsPrimary)
            .Select(t => t.Teacher!.Name),
            x.Type,
            x.Status,
            x.Reason,
            x.ReviewComment,
            x.SourceScheduleEntryId,
            x.SourceWeek,
            x.SourceDate,
            x.SourceStartPeriod,
            x.SourcePeriodCount,
            SourceClassroomName = x.SourceClassroomId == null
            ? null
            : db.Classrooms
                .Where(room => room.Id == x.SourceClassroomId)
                .Select(room => room.Building!.Name + " " + room.Name)
                .FirstOrDefault(),
            x.TargetDate,
            x.DayOfWeek,
            x.StartPeriod,
            x.PeriodCount,
            ClassroomName = x.Classroom != null ? x.Classroom.Name : null,
            BuildingName = x.Classroom != null ? x.Classroom.Building!.Name : null,
            SubstituteTeacherName = x.SubstituteTeacher != null ? x.SubstituteTeacher.Name : null,
            x.CancelWeek,
            x.CancelDate,
            x.ApplicantUserId,
            x.SubmittedAt,
            x.ReviewedAt,
            x.CreatedAt
        };

    private sealed record SourceOccurrence(
        ScheduleEntry Entry,
        AcademicTerm Term,
        int Week,
        DateOnly Date);

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "CourseAdjustments.Errors.Title"),
            Detail = LocalizeCourseAdjustmentMessage(detail),
            Status = StatusCodes.Status409Conflict
        });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: LocalizeCourseAdjustmentMessage(detail));

    private string LocalizeCourseAdjustmentMessage(string detail) =>
        CourseAdjustmentsErrorKeys.TryGetValue(detail, out var key) ? SharedResourceText.Get(localizer, key) : detail;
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
