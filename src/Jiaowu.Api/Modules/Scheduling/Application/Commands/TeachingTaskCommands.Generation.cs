using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Scheduling.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed partial class TeachingTaskCommands
{
    internal async Task<ScheduleResult> GeneratePublicCourseTasks(
        PublicCourseTaskGenerationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.StartWeek > request.EndWeek)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.InvalidWeekRange"));
        var term = await db.AcademicTerms.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled && !x.IsArchived,
                cancellationToken);
        if (term is null) return ScheduleResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTermDoesNotExistOrIsDisabled"));
        var course = await db.Courses.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == request.CourseId && x.IsEnabled && !x.IsArchived,
                cancellationToken);
        if (course is null) return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.CourseUnavailable"));
        if (!access.CanManage(course)) return new ScheduleResult(ScheduleStatus.Denied);
        var hoursProblem = TeachingTaskHours.Validate(
            course,
            request.StartWeek,
            request.EndWeek,
            request.WeeklyHours,
            TeachingTaskSchedulingMode.Standard);
        if (hoursProblem is not null) return ScheduleResult.Invalid(hoursProblem);
        if (course.Nature is not (CourseNature.GeneralRequired or CourseNature.GeneralElective))
            return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.UnsupportedCourseForMergedClasses"));
        var scopedCollegeId = access.ScopedCollegeId();
        if (scopedCollegeId.HasValue && course.CollegeId != scopedCollegeId.Value)
            return new ScheduleResult(ScheduleStatus.Denied);

        var classIds = request.ClassIds.Distinct().ToArray();
        if (classIds.Length == 0) return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.AdministrativeClassRequired"));
        var classesQuery = db.AdministrativeClasses
            .Where(x => x.IsEnabled)
            .WhereIn(classIds, x => x.Id)
            .Include(x => x.Major)
            .Include(x => x.Students)
            .AsQueryable();
        if (scopedCollegeId.HasValue)
            classesQuery = classesQuery.Where(x => x.Major!.CollegeId == scopedCollegeId.Value);
        var classes = await classesQuery
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken);
        if (classes.Count != classIds.Length)
            return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.InvalidAdministrativeClasses"));

        return await db.ExecuteInRetriableTransactionAsync<ScheduleResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var assignedClassIds = await db.TeachingTaskClasses.AsNoTracking()
                    .Where(x =>
                        x.TeachingTask!.AcademicTermId == request.AcademicTermId &&
                        x.TeachingTask.CourseId == request.CourseId)
                    .WhereIn(classIds, x => x.AdministrativeClassId)
                    .Select(x => x.AdministrativeClassId)
                    .Distinct()
                    .ToListAsync(cancellationToken);
                if (assignedClassIds.Count > 0)
                {
                    var names = classes
                        .Where(x => assignedClassIds.Contains(x.Id))
                        .Select(x => x.Name);
                    return ScheduleResult.Conflict(
                        SharedResourceText.Get("TeachingTasks.Generate.ClassesAlreadyAssigned", string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), names)));
                }

                var eligibleTeachers = await db.TeacherCourseApplications.AsNoTracking()
                    .Where(x =>
                        x.AcademicTermId == request.AcademicTermId &&
                        x.CourseId == request.CourseId &&
                        x.Status == TeacherCourseApplicationStatus.Approved &&
                        x.Teacher!.Status == TeacherStatus.Active && !x.Teacher.IsArchived)
                    .Where(x => !scopedCollegeId.HasValue ||
                        x.Teacher!.CollegeId == scopedCollegeId.Value)
                    .Select(x => x.Teacher!)
                    .ToListAsync(cancellationToken);
                if (eligibleTeachers.Count == 0)
                    return ScheduleResult.Conflict(SharedResourceText.Get("TeachingTasks.Messages.NoQualifiedTeachers"));

                var eligibleTeacherIds = eligibleTeachers.Select(x => x.Id).ToArray();
                var existingLoads = await db.TeachingTaskTeachers.AsNoTracking()
                    .Where(x =>
                        x.TeachingTask!.AcademicTermId == request.AcademicTermId &&
                        x.TeachingTask.Status != TeachingTaskStatus.Closed)
                    .WhereIn(eligibleTeacherIds, x => x.TeacherId)
                    .GroupBy(x => x.TeacherId)
                    .Select(group => new { TeacherId = group.Key, Count = group.Count() })
                    .ToDictionaryAsync(x => x.TeacherId, x => x.Count, cancellationToken);
                var existingNumbers = await db.TeachingTasks.AsNoTracking()
                    .Where(x => x.AcademicTermId == request.AcademicTermId)
                    .Select(x => x.TaskNumber)
                    .ToHashSetAsync(cancellationToken);
                var batchCode =
                    $"AUTO-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..31];
                var groups = classes.Chunk(request.ClassesPerTask).ToList();
                var teacherAssignments = PublicCourseTaskAssignmentPlanner.AssignTeachers(
                    eligibleTeacherIds,
                    existingLoads,
                    groups.Count);
                var created = new List<TeachingTask>();
                for (var index = 0; index < groups.Count; index++)
                {
                    var teacher = eligibleTeachers.First(x => x.Id == teacherAssignments[index]);
                    var group = groups[index];
                    var taskNumber = NextTaskNumber(
                        term.Code,
                        course.Code,
                        index + 1,
                        existingNumbers);
                    existingNumbers.Add(taskNumber);
                    var studentCount = group.Sum(administrativeClass =>
                        administrativeClass.Students.Count(student =>
                            student.Status == StudentStatus.Active));
                    var task = new TeachingTask
                    {
                        TaskNumber = taskNumber,
                        Name = SharedResourceText.GetDefault("TeachingTasks.Generate.TaskName", course.Name, index + 1),
                        AcademicTermId = term.Id,
                        CourseId = course.Id,
                        Capacity = Math.Max(1, studentCount),
                        StartWeek = request.StartWeek,
                        EndWeek = request.EndWeek,
                        WeeklyHours = request.WeeklyHours,
                        GenerationBatchCode = batchCode,
                        Notes = SharedResourceText.GetDefault("TeachingTasks.Generate.TaskNotes"),
                        Teachers =
                        [
                            new TeachingTaskTeacher
                    {
                        TeacherId = teacher.Id,
                        IsPrimary = true
                    }
                        ],
                        Classes = group.Select(administrativeClass =>
                            new TeachingTaskClass
                            {
                                AdministrativeClassId = administrativeClass.Id
                            }).ToList()
                    };
                    created.Add(task);
                }

                db.TeachingTasks.AddRange(created);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                await cache.RemoveByTagAsync(
                    AppCacheTags.Timetables,
                    cancellationToken);
                return ScheduleResult.Updated(new
                {
                    BatchCode = batchCode,
                    CreatedCount = created.Count,
                    Tasks = created.Select(task => new
                    {
                        task.Id,
                        task.TaskNumber,
                        task.Name,
                        TeacherName = eligibleTeachers
                            .First(x => x.Id == task.Teachers.Single().TeacherId).Name,
                        ClassNames = classes
                            .Where(x => task.Classes.Any(item =>
                                item.AdministrativeClassId == x.Id))
                            .Select(x => x.Name),
                        task.Capacity
                    })
                });
            },
            cancellationToken,
            IsolationLevel.Serializable);
    }

    private static string NextTaskNumber(
        string termCode,
        string courseCode,
        int sequence,
        IReadOnlySet<string> existing)
    {
        var prefix = $"{termCode}-{courseCode}"
            .Replace(" ", string.Empty, StringComparison.Ordinal);
        if (prefix.Length > 31) prefix = prefix[..31];
        var candidateSequence = sequence;
        while (true)
        {
            var candidate = $"{prefix}-A{candidateSequence:D2}";
            if (!existing.Contains(candidate)) return candidate;
            candidateSequence++;
        }
    }
}
