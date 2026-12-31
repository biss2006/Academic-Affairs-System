using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Scheduling.Contracts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed partial class TeachingTaskCommands
{
    private async Task<ScheduleResult?> ValidateRequestAsync(
        TeachingTaskRequest request,
        CancellationToken cancellationToken)
    {
        if (request.StartWeek > request.EndWeek)
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Entry.InvalidWeekRange"));
        var course = await db.Courses.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == request.CourseId && x.IsEnabled && !x.IsArchived, cancellationToken);
        if (course is null) return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.CourseUnavailable"));
        if (!access.CanManage(course)) return new ScheduleResult(ScheduleStatus.Denied);
        if (!Enum.IsDefined(request.SchedulingMode))
            return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.InvalidDeliveryMode"));
        var hoursProblem = TeachingTaskHours.Validate(
            course,
            request.StartWeek,
            request.EndWeek,
            request.WeeklyHours,
            request.SchedulingMode);
        if (hoursProblem is not null) return ScheduleResult.Invalid(hoursProblem);
        var collegeId = access.ScopedCollegeId();
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled && !x.IsArchived,
                cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTermDoesNotExistOrIsDisabled"));

        var teacherIds = request.TeacherIds.Distinct().ToArray();
        if (request.PrimaryTeacherId.HasValue &&
            !teacherIds.Contains(request.PrimaryTeacherId.Value))
            return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.LeadTeacherNotAssigned"));
        if (await db.Teachers
                .Where(x => x.Status == TeacherStatus.Active && !x.IsArchived)
                .WhereIn(teacherIds, x => x.Id)
                .CountAsync(cancellationToken) != teacherIds.Length)
            return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.AssignedTeachersUnavailable"));
        if (teacherIds.Length > 0 &&
            await db.TeacherCourseApplications
                .Where(x =>
                    x.AcademicTermId == request.AcademicTermId &&
                    x.CourseId == request.CourseId &&
                    x.Status == TeacherCourseApplicationStatus.Approved)
                .WhereIn(teacherIds, x => x.TeacherId)
                .CountAsync(cancellationToken) != teacherIds.Length)
            return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.QualificationRequired"));

        var classIds = request.ClassIds.Distinct().ToArray();
        if (classIds.Length > 0)
        {
            var classes = db.AdministrativeClasses.AsNoTracking()
                .WhereIn(classIds, x => x.Id);
            if (collegeId.HasValue)
                classes = classes.Where(x => x.Major!.CollegeId == collegeId.Value);
            if (await classes.CountAsync(cancellationToken) != classIds.Length)
                return ScheduleResult.Invalid(SharedResourceText.Get("TeachingTasks.Messages.InvalidAdministrativeClasses"));
        }
        return null;
    }

    private static void SetAssignments(TeachingTask task, TeachingTaskRequest request)
    {
        foreach (var teacherId in request.TeacherIds.Distinct())
        {
            task.Teachers.Add(new TeachingTaskTeacher
            {
                TeacherId = teacherId,
                IsPrimary = teacherId == request.PrimaryTeacherId
            });
        }
        foreach (var classId in request.ClassIds.Distinct())
        {
            task.Classes.Add(new TeachingTaskClass
            {
                AdministrativeClassId = classId
            });
        }
    }

    private async Task<string?> ValidatePublishingTasksAsync(
        IReadOnlyCollection<TeachingTask> tasks,
        CancellationToken cancellationToken)
    {
        if (await HasArchivedDependenciesAsync(tasks.Select(x => x.Id).ToArray(), cancellationToken))
            return SharedResourceText.Get("TeachingTasks.Publish.ArchivedDependencies");
        var invalidStatus = tasks.FirstOrDefault(x => x.Status != TeachingTaskStatus.Draft);
        if (invalidStatus is not null)
            return PublishingProblem(
                tasks,
                invalidStatus,
                SharedResourceText.Get("TeachingTasks.Publish.DraftRequired"));

        var invalidPrimaryTeacher = tasks.FirstOrDefault(x =>
            x.Teachers.Count == 0 || x.Teachers.Count(item => item.IsPrimary) != 1);
        if (invalidPrimaryTeacher is not null)
            return PublishingProblem(
                tasks,
                invalidPrimaryTeacher,
                SharedResourceText.Get("TeachingTasks.Publish.PrimaryTeacherRequired"));

        var termIds = tasks.Select(x => x.AcademicTermId).Distinct().ToArray();
        var courseIds = tasks.Select(x => x.CourseId).Distinct().ToArray();
        var teacherIds = tasks
            .SelectMany(x => x.Teachers)
            .Select(x => x.TeacherId)
            .Distinct()
            .ToArray();
        var approvedApplications = await db.TeacherCourseApplications
            .AsNoTracking()
            .Where(x => x.Status == TeacherCourseApplicationStatus.Approved)
            .WhereIn(termIds, x => x.AcademicTermId)
            .WhereIn(courseIds, x => x.CourseId)
            .WhereIn(teacherIds, x => x.TeacherId)
            .Select(x => new { x.AcademicTermId, x.CourseId, x.TeacherId })
            .ToListAsync(cancellationToken);
        var approvedAssignments = approvedApplications
            .Select(x => (x.AcademicTermId, x.CourseId, x.TeacherId))
            .ToHashSet();
        var unapprovedTeacher = tasks.FirstOrDefault(task =>
            task.Teachers.Any(teacher =>
                !approvedAssignments.Contains(
                    (task.AcademicTermId, task.CourseId, teacher.TeacherId))));
        if (unapprovedTeacher is not null)
            return PublishingProblem(
                tasks,
                unapprovedTeacher,
                SharedResourceText.Get("TeachingTasks.Publish.TeacherCourseApprovalRequired"));

        foreach (var task in tasks)
        {
            var studentCount = task.Classes.Sum(x =>
                x.AdministrativeClass!.Students.Count(student =>
                    student.Status == StudentStatus.Active));
            if (studentCount > task.Capacity)
                return PublishingProblem(
                    tasks,
                    task,
                    SharedResourceText.Get("TeachingTasks.Publish.InsufficientCapacity", studentCount));
        }

        return null;
    }

    private static string PublishingProblem(
        IReadOnlyCollection<TeachingTask> tasks,
        TeachingTask task,
        string detail) =>
        tasks.Count == 1 ? detail : SharedResourceText.Get("TeachingTasks.Batch.PublishFailed", task.Name, detail);
}
