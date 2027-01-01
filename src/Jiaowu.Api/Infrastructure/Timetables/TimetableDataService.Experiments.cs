using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Timetables;

public sealed partial class TimetableDataService
{
    private async Task<List<TimetableEntryDto>> LoadExperimentEntriesAsync(
        TimetableResourceType resourceType,
        TimetableTermDto term,
        Guid? studentId,
        CancellationToken cancellationToken)
    {
        if (resourceType != TimetableResourceType.Class || !studentId.HasValue)
            return [];
        if (!await db.Students.AnyAsync(x => x.Id == studentId.Value && x.Status == StudentStatus.Active, cancellationToken))
            return [];

        var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(
            db,
            studentId.Value);
        var blockedTaskIds = TeachingTaskRosterQuery.BlockedTaskIdsForStudent(db, studentId.Value);
        var sessions = await db.ExperimentSessions.AsNoTracking()
            .TagWith("Timetable.LoadExperimentEntries")
            .AsSplitQuery()
            .Where(x =>
                x.ExperimentProject!.TeachingTask!.AcademicTermId == term.Id &&
                (x.ExperimentProject.Status ==
                    ExperimentProjectStatus.Published ||
                 x.ExperimentProject.Status ==
                    ExperimentProjectStatus.Closed) &&
                x.Status == ExperimentSessionStatus.Scheduled)
            .Where(x => !blockedTaskIds.Contains(x.ExperimentProject!.TeachingTaskId) &&
                (x.ExperimentProject.ArrangementMode ==
                    ExperimentArrangementMode.Centralized && rosterTaskIds.Contains(x.ExperimentProject.TeachingTaskId) ||
                (x.ExperimentProject.ArrangementMode ==
                    ExperimentArrangementMode.SelfScheduled &&
                 x.Bookings.Any(booking =>
                     booking.StudentId == studentId.Value &&
                     booking.Status == ExperimentBookingStatus.Booked))))
            .OrderBy(x => x.SessionDate)
            .ThenBy(x => x.StartPeriod)
            .ThenBy(x => x.ExperimentProject!.Code)
            .Select(x => new ExperimentSessionProjection(
                x.Id,
                x.ExperimentProjectId,
                x.ExperimentProject!.Code,
                x.ExperimentProject.Name,
                x.ExperimentProject.ArrangementMode,
                x.ExperimentProject.TeachingTaskId,
                x.ExperimentProject.TeachingTask!.TaskNumber,
                x.ExperimentProject.TeachingTask.Name,
                x.ExperimentProject.TeachingTask.Course!.Code,
                x.ExperimentProject.TeachingTask.Course.Name,
                x.ExperimentProject.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name)
                    .ToList(),
                x.ExperimentProject.TeachingTask.Classes
                    .Select(item => item.AdministrativeClass!.Name)
                    .ToList(),
                x.Classroom!.Name,
                x.Classroom.Building!.Name,
                x.Classroom.Building.Campus!.Name,
                x.SessionDate,
                x.StartPeriod,
                x.PeriodCount,
                x.Notes,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);

        var termMonday = StartOfWeek(term.StartDate);
        return sessions.Select(x =>
        {
            var week = (x.SessionDate.DayNumber - termMonday.DayNumber) / 7 + 1;
            var dayOfWeek = x.SessionDate.DayOfWeek == DayOfWeek.Sunday
                ? 7
                : (int)x.SessionDate.DayOfWeek;
            return new TimetableEntryDto(
                x.Id,
                x.TeachingTaskId,
                x.TaskNumber,
                x.TaskName,
                x.CourseCode,
                x.CourseName,
                x.TeacherNames,
                x.ClassNames,
                x.ClassroomName,
                x.BuildingName,
                x.CampusName,
                dayOfWeek,
                x.StartPeriod,
                x.PeriodCount,
                week,
                week,
                WeekPattern.All,
                x.Notes,
                false,
                null,
                null,
                x.UpdatedAt,
                true,
                x.ExperimentProjectId,
                x.ProjectCode,
                x.ProjectName,
                x.SessionDate,
                x.ArrangementMode);
        }).ToList();
    }

    private static DateOnly StartOfWeek(DateOnly date)
    {
        var dayOfWeek = date.DayOfWeek == DayOfWeek.Sunday
            ? 7
            : (int)date.DayOfWeek;
        return date.AddDays(1 - dayOfWeek);
    }

    private sealed record ExperimentSessionProjection(
        Guid Id,
        Guid ExperimentProjectId,
        string ProjectCode,
        string ProjectName,
        ExperimentArrangementMode ArrangementMode,
        Guid TeachingTaskId,
        string TaskNumber,
        string TaskName,
        string CourseCode,
        string CourseName,
        List<string> TeacherNames,
        List<string> ClassNames,
        string ClassroomName,
        string BuildingName,
        string CampusName,
        DateOnly SessionDate,
        int StartPeriod,
        int PeriodCount,
        string? Notes,
        DateTime UpdatedAt);
}
