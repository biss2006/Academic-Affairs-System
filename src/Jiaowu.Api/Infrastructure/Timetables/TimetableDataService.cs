using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Timetables;

public sealed partial class TimetableDataService(AppDbContext db)
{
    public async Task<TimetableData?> BuildAsync(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid? academicTermId,
        Guid? schedulePlanId,
        bool allowUnpublishedPlan,
        Guid? studentId,
        TimetableStudentDto? student,
        CancellationToken cancellationToken)
    {
        var subject = await LoadSubjectAsync(resourceType, resourceId, cancellationToken);
        if (subject is null) return null;

        var term = await ResolveTermAsync(academicTermId, cancellationToken);
        if (term is null) return null;
        var plan = await ResolvePlanAsync(
            term.Id,
            schedulePlanId,
            allowUnpublishedPlan,
            cancellationToken);
        var slots = await db.ScheduleTimeSlots.AsNoTracking()
            .TagWith("Timetable.LoadTimeSlots")
            .Where(x => x.AcademicTermId == term.Id && x.IsEnabled)
            .OrderBy(x => x.PeriodNumber)
            .Select(x => new TimetableSlotDto(
                x.PeriodNumber,
                x.Name,
                x.StartsAt,
                x.EndsAt))
            .ToListAsync(cancellationToken);

        var entries = new List<TimetableEntryDto>();
        if (plan is not null)
        {
            var source = db.ScheduleEntries.AsNoTracking()
                .Where(x => x.SchedulePlanId == plan.Id);
            switch (resourceType)
            {
                case TimetableResourceType.Class:
                    if (studentId.HasValue)
                    {
                        var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, studentId.Value);
                        source = source.Where(x => rosterTaskIds.Contains(x.TeachingTaskId));
                    }
                    else
                    {
                        source = source.Where(x =>
                            x.TeachingTask!.Classes.Any(item =>
                                item.AdministrativeClassId == resourceId));
                    }
                    break;
                case TimetableResourceType.Teacher:
                    source = source.Where(x =>
                        x.TeachingTask!.Teachers.Any(item => item.TeacherId == resourceId));
                    break;
                case TimetableResourceType.Classroom:
                    source = source.Where(x => x.ClassroomId == resourceId);
                    break;
            }

            entries = await source
                .TagWith("Timetable.LoadScheduleEntries")
                .OrderBy(x => x.DayOfWeek)
                .ThenBy(x => x.StartPeriod)
                .ThenBy(x => x.TeachingTask!.Course!.Code)
                .Select(x => new TimetableEntryDto(
                    x.Id,
                    x.TeachingTaskId,
                    x.TeachingTask!.TaskNumber,
                    x.TeachingTask.Name,
                    x.TeachingTask.Course!.Code,
                    x.TeachingTask.Course.Name,
                    x.TeachingTask.Teachers
                        .OrderByDescending(item => item.IsPrimary)
                        .Select(item => item.Teacher!.Name),
                    x.TeachingTask.Classes
                        .Select(item => item.AdministrativeClass!.Name),
                    x.Classroom == null ? "不占用教室" : x.Classroom.Name,
                    x.Classroom == null ? null : x.Classroom.Building!.Name,
                    x.Classroom == null ? null : x.Classroom.Building!.Campus!.Name,
                    x.DayOfWeek,
                    x.StartPeriod,
                    x.PeriodCount,
                    x.StartWeek,
                    x.EndWeek,
                    x.WeekPattern,
                    x.Notes,
                    false,
                    null,
                    null,
                    x.UpdatedAt,
                    false,
                    null,
                    null,
                    null,
                    null,
                    null,
                    x.Kind))
                .ToListAsync(cancellationToken);
        }

        var flexibleCourses = await LoadFlexibleCoursesAsync(
            resourceType,
            resourceId,
            term.Id,
            studentId,
            cancellationToken);

        // Load exam sessions for student/teacher timetables
        var examEntries = await LoadExamEntriesAsync(
            resourceType, resourceId, term.Id, studentId, slots, cancellationToken);
        var experimentEntries = await LoadExperimentEntriesAsync(
            resourceType, term, studentId, cancellationToken);

        return new TimetableData(
            term,
            subject,
            resourceType == TimetableResourceType.Class ? subject : null,
            student,
            plan,
            slots,
            entries,
            flexibleCourses,
            examEntries)
        {
            ExperimentEntries = experimentEntries
        };
    }

    private async Task<TimetableSubjectDto?> LoadSubjectAsync(
        TimetableResourceType resourceType,
        Guid resourceId,
        CancellationToken cancellationToken)
    {
        return resourceType switch
        {
            TimetableResourceType.Class => await db.AdministrativeClasses.AsNoTracking()
                .Where(x => x.Id == resourceId && x.IsEnabled)
                .Select(x => new TimetableSubjectDto(
                    x.Id,
                    x.Code,
                    x.Name,
                    TimetableResourceType.Class,
                    x.Grade,
                    x.MajorId,
                    x.Major!.Name,
                    x.Major.CollegeId,
                    x.Major.College!.Name,
                    null,
                    null,
                    null))
                .FirstOrDefaultAsync(cancellationToken),
            TimetableResourceType.Teacher => await db.Teachers.AsNoTracking()
                .Where(x => x.Id == resourceId && x.Status == TeacherStatus.Active)
                .Select(x => new TimetableSubjectDto(
                    x.Id,
                    x.TeacherNumber,
                    x.Name,
                    TimetableResourceType.Teacher,
                    null,
                    null,
                    null,
                    x.CollegeId,
                    x.College!.Name,
                    null,
                    null,
                    x.Title))
                .FirstOrDefaultAsync(cancellationToken),
            TimetableResourceType.Classroom => await db.Classrooms.AsNoTracking()
                .Where(x => x.Id == resourceId && x.IsEnabled)
                .Select(x => new TimetableSubjectDto(
                    x.Id,
                    x.Code,
                    x.Name,
                    TimetableResourceType.Classroom,
                    null,
                    null,
                    null,
                    null,
                    null,
                    x.Building!.CampusId,
                    x.BuildingId,
                    $"{x.Building.Campus!.Name} · {x.Building.Name} · {x.Capacity} 人"))
                .FirstOrDefaultAsync(cancellationToken),
            _ => null
        };
    }

    private async Task<TimetableTermDto?> ResolveTermAsync(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var query = db.AcademicTerms.AsNoTracking().Where(x => x.IsEnabled);
        if (academicTermId.HasValue)
            query = query.Where(x => x.Id == academicTermId);
        else
            query = query.OrderByDescending(x => x.IsCurrent)
                .ThenBy(x => x.IsArchived)
                .ThenByDescending(x => x.StartDate);
        return await query.Select(x => new TimetableTermDto(
                x.Id,
                x.Name,
                x.AcademicYear,
                x.Season,
                x.StartDate,
                x.EndDate,
                x.IsCurrent))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<TimetablePlanDto?> ResolvePlanAsync(
        Guid academicTermId,
        Guid? schedulePlanId,
        bool allowUnpublishedPlan,
        CancellationToken cancellationToken)
    {
        var query = db.SchedulePlans.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId);
        if (schedulePlanId.HasValue)
            query = query.Where(x => x.Id == schedulePlanId);
        if (!allowUnpublishedPlan)
            query = query.Where(x => x.Status == SchedulePlanStatus.Published);
        else
            query = query.Where(x => x.Status != SchedulePlanStatus.Archived);
        return await query
            .OrderByDescending(x => x.Status == SchedulePlanStatus.Published)
            .ThenByDescending(x => x.PublishedAt)
            .ThenByDescending(x => x.CreatedAt)
            .Select(x => new TimetablePlanDto(
                x.Id,
                x.Name,
                x.Version,
                x.Status,
                x.PublishedAt,
                x.UpdatedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<List<FlexibleCourseDto>> LoadFlexibleCoursesAsync(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid academicTermId,
        Guid? studentId,
        CancellationToken cancellationToken)
    {
        if (resourceType == TimetableResourceType.Classroom) return [];
        var source = db.TeachingTasks.AsNoTracking()
            .Where(x =>
                x.AcademicTermId == academicTermId &&
                x.Status == TeachingTaskStatus.Published &&
                x.SchedulingMode == TeachingTaskSchedulingMode.Flexible);
        if (resourceType == TimetableResourceType.Teacher)
        {
            source = source.Where(x =>
                x.Teachers.Any(item => item.TeacherId == resourceId));
        }
        else if (studentId.HasValue)
        {
            var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, studentId.Value);
            source = source.Where(x => rosterTaskIds.Contains(x.Id));
        }
        else
        {
            source = source.Where(x =>
                x.Classes.Any(item => item.AdministrativeClassId == resourceId));
        }

        return await source
            .TagWith("Timetable.LoadFlexibleCourses")
            .OrderBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Select(x => new FlexibleCourseDto(
                x.Id,
                x.TaskNumber,
                x.Name,
                x.Course!.Code,
                x.Course.Name,
                x.Course.Credits,
                x.Course.TotalHours,
                x.StartWeek,
                x.EndWeek,
                x.WeeklyHours,
                x.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                x.Classes.Select(item => item.AdministrativeClass!.Name),
                x.Notes,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    private static TimetableEntryDto MapToEntryDto(
        ExamSessionProjection x,
        IReadOnlyDictionary<int, TimetableSlotDto> slotLookup)
    {
        var dayOfWeek = x.ExamDate.DayOfWeek == 0
            ? 7
            : (int)x.ExamDate.DayOfWeek;
        var teacherNames = x.InvigilatorNames.Count > 0
            ? x.TeacherNames.Concat(
                new[] { "监考：" + string.Join("、", x.InvigilatorNames) })
            : x.TeacherNames;
        return new TimetableEntryDto(
            x.ExamRoomId,
            x.TeachingTaskId,
            x.TaskNumber,
            x.TaskName,
            x.CourseCode,
            x.CourseName,
            teacherNames,
            x.ClassNames,
            x.ClassroomName,
            x.BuildingName,
            x.CampusName,
            dayOfWeek,
            x.StartPeriod,
            x.PeriodCount,
            1, 1,
            WeekPattern.All,
            x.Notes,
            true,
            x.PlanName,
            x.ExamDate,
            x.UpdatedAt);
    }
}
