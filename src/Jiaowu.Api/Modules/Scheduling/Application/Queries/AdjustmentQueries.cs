using static Jiaowu.Api.Modules.Scheduling.Domain.AdjustmentCalendar;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Queries;

internal sealed class AdjustmentQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly AdjustmentAccess access = new(db, currentUserDataScope);

    internal async Task<object> GetSubstituteTeacherOptions(CancellationToken cancellationToken) =>
        await access.ActiveSubstituteTeachers()
            .OrderBy(x => x.Name)
            .ThenBy(x => x.TeacherNumber)
            .Select(x => new { x.Id, x.Name, x.TeacherNumber })
            .ToListAsync(cancellationToken);

    internal async Task<object> GetTaskOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = access.AccessibleTeachingTasks().AsNoTracking()
            .Where(x => x.Status == TeachingTaskStatus.Published);
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);

        return await source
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
            .ToListAsync(cancellationToken);
    }

    internal async Task<object?> GetSessionOptions(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var task = await access.AccessibleTeachingTasks().AsNoTracking()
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
        if (task is null) return null;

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

        return new
        {
            Task = task,
            Sessions = sessions,
            Classrooms = classrooms,
            HasConfiguredPeriods = periods.Count > 0,
            Periods = periods.Where(x => x.IsEnabled)
        };
    }

    internal async Task<CursorPagedResult<object>> GetMine(
        Guid? academicTermId, CourseAdjustmentStatus? status, CreatedCursor? after,
        int pageSize, CancellationToken cancellationToken)
    {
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
        return new CursorPagedResult<object>(items,
            hasMore && last is not null
                ? CursorToken.Encode(new CreatedCursor(last.CreatedAt, last.Id)) : null,
            hasMore, pageSize);
    }

    internal async Task<CursorPagedResult<object>> GetPendingReviews(
        Guid? academicTermId, SubmittedCursor? after, int pageSize,
        CancellationToken cancellationToken, Guid? adjustmentId)
    {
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
        return new CursorPagedResult<object>(items,
            hasMore && last is not null
                ? CursorToken.Encode(new SubmittedCursor(last.SubmittedAt, last.Id)) : null,
            hasMore, pageSize);
    }

    internal sealed record CreatedCursor(DateTime CreatedAt, Guid Id);
    internal sealed record SubmittedCursor(DateTime SubmittedAt, Guid Id);

    internal async Task<object?> GetDetail(Guid id, CancellationToken cancellationToken)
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
        return adj;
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
}
