using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Queries;

internal sealed class ScheduleSettingsQueries(AppDbContext db)
{
    public async Task<object> GetOptimizationSettingsAsync(
        Guid academicTermId,
        CancellationToken cancellationToken)
    {
        var settings = await db.ScheduleOptimizationSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.AcademicTermId == academicTermId, cancellationToken)
            ?? ScheduleOptimizationSettings.CreateDefault(academicTermId);
        return ScheduleSettingsResponse.From(settings);
    }

    public async Task<object?> GetTermSetupAsync(Guid id, CancellationToken token)
    {
        var term = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.Id == id && x.IsEnabled && !x.IsArchived)
            .Select(x => new { x.StartDate, x.EndDate }).SingleOrDefaultAsync(token);
        if (term is null) return null;

        var slots = db.ScheduleTimeSlots.Where(x => x.AcademicTermId == id);
        var tasks = db.TeachingTasks.Where(x => x.AcademicTermId == id && x.Status != TeachingTaskStatus.Closed);
        var published = tasks.Where(x => x.Status == TeachingTaskStatus.Published);
        var rounds = db.CourseSelectionRounds.Where(x => x.AcademicTermId == id);
        var cohorts = db.AdministrativeClasses.Where(x => x.IsEnabled)
            .Select(x => new { x.MajorId, x.Grade }).Distinct();
        return new
        {
            term.StartDate,
            term.EndDate,
            CalendarWeeks = (term.EndDate.DayNumber - term.StartDate.DayNumber) / 7 + 1,
            Slots = await slots.CountAsync(token),
            EnabledSlots = await slots.CountAsync(x => x.IsEnabled, token),
            Holidays = await db.AcademicCalendarEvents.CountAsync(x => x.AcademicTermId == id && x.IsEnabled &&
                x.Source == AcademicCalendarEventSource.HolidayCn && x.StartsOn <= term.EndDate &&
                (x.EndsOn ?? x.StartsOn) >= term.StartDate, token),
            Cohorts = await cohorts.CountAsync(token),
            MissingPlans = await cohorts.CountAsync(c => !db.CurriculumPlans.Any(p =>
                p.MajorId == c.MajorId && p.EffectiveGrade == c.Grade && p.Status == CurriculumPlanStatus.Published), token),
            Classrooms = await db.Classrooms.CountAsync(x => x.IsEnabled && x.Capacity > 0, token),
            Courses = await tasks.Select(x => x.CourseId).Distinct().CountAsync(token),
            Drafts = await tasks.CountAsync(x => x.Status == TeachingTaskStatus.Draft, token),
            Published = await published.CountAsync(token),
            MissingTeachers = await tasks.CountAsync(x => !x.Teachers.Any(), token),
            Unscheduled = await published.CountAsync(x => x.SchedulingMode == TeachingTaskSchedulingMode.Standard &&
                !db.ScheduleEntries.Any(e => e.TeachingTaskId == x.Id && e.SchedulePlan!.AcademicTermId == id &&
                    e.SchedulePlan.Status == SchedulePlanStatus.Published), token),
            Rounds = await rounds.CountAsync(token),
            EmptyRounds = await rounds.CountAsync(x => x.Status == CourseSelectionRoundStatus.Draft && !x.Offerings.Any(), token),
            OpenRounds = await rounds.CountAsync(x => x.Status == CourseSelectionRoundStatus.Open, token)
        };
    }

    public async Task<object> GetTimeSlotsAsync(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        await db.ScheduleTimeSlots.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId)
            .OrderBy(x => x.PeriodNumber)
            .Select(x => new
            {
                x.Id,
                x.PeriodNumber,
                x.Name,
                StartsAt = x.StartsAt.ToString("HH:mm"),
                EndsAt = x.EndsAt.ToString("HH:mm"),
                x.IsEnabled
            })
            .ToListAsync(cancellationToken);

    public async Task<object> GetConstraintsAsync(
        Guid academicTermId,
        CancellationToken cancellationToken)
    {
        var tasks = await db.TeachingTasks.AsNoTracking()
            .Where(x =>
                x.AcademicTermId == academicTermId &&
                x.Status == TeachingTaskStatus.Published)
            .OrderBy(x => x.TaskNumber)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                x.Name,
                CourseCode = x.Course!.Code,
                CourseName = x.Course!.Name,
                CollegeId = x.Course.CollegeId,
                CollegeName = x.Course.College!.Name,
                TeacherNames = x.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                x.Capacity,
                x.StartWeek,
                x.EndWeek,
                x.WeeklyHours,
                CourseTotalHours = x.Course.TotalHours,
                CoursePracticeHours = x.Course.PracticeHours,
                x.SchedulingMode
            })
            .ToListAsync(cancellationToken);
        var taskIds = tasks.Select(x => x.Id).ToList();
        var constraints = await db.TeachingTaskScheduleConstraints.AsNoTracking()
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .Include(x => x.AllowedClassrooms)
            .Include(x => x.AllowedExperimentClassrooms)
            .ToDictionaryAsync(x => x.TeachingTaskId, cancellationToken);
        return tasks.Select(task =>
        {
            constraints.TryGetValue(task.Id, out var constraint);
            return new
            {
                task.Id,
                task.TaskNumber,
                task.Name,
                task.CourseCode,
                task.CourseName,
                task.CollegeId,
                task.CollegeName,
                task.TeacherNames,
                task.Capacity,
                task.StartWeek,
                task.EndWeek,
                task.WeeklyHours,
                task.CourseTotalHours,
                task.CoursePracticeHours,
                task.SchedulingMode,
                HasCustomConstraint = constraint is not null,
                RequiresClassroom = task.SchedulingMode == TeachingTaskSchedulingMode.Flexible
                     ? false
                     : constraint?.RequiresClassroom ?? true,
                constraint?.RequiredCampusId,
                constraint?.RequiredBuildingId,
                constraint?.ExperimentRequiredCampusId,
                constraint?.ExperimentRequiredBuildingId,
                AllowedDayOfWeeks = ParseDays(constraint?.AllowedDayOfWeeks),
                constraint?.EarliestPeriod,
                constraint?.LatestPeriod,
                PreferredDayOfWeeks = ParseDays(constraint?.PreferredDayOfWeeks),
                constraint?.PreferredEarliestPeriod,
                constraint?.PreferredLatestPeriod,
                AllowedClassroomIds = constraint?.AllowedClassrooms
                    .Select(x => x.ClassroomId) ?? [],
                AllowedExperimentClassroomIds = constraint?.AllowedExperimentClassrooms
                    .Select(x => x.ClassroomId) ?? [],
                AllowedExperimentVenueNatures = constraint?.AllowedExperimentVenueNatures ?? 0
            };
        }).ToArray();
    }

    private static int[] ParseDays(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(int.Parse)
                .ToArray();
}
