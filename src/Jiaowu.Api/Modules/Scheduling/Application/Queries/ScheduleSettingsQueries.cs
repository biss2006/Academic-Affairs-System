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
