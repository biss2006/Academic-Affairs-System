using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Jiaowu.Api.Modules.Dashboard.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.Dashboard.Application.Queries;

internal sealed class DashboardGreetingQuery(AppDbContext db, IStringLocalizer<SharedResource> localizer)
{
    private string L(string key, params object[] arguments) => localizer[key, arguments].Value;

    public async Task<DashboardGreeting> GetAsync(CurrentUserScope scope, CancellationToken cancellationToken)
    {

        var currentTermId = await db.AcademicTerms.AsNoTracking()
            .Where(x => x.IsCurrent)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return await BuildGreetingAsync(
            scope,
            currentTermId,
            null,
            null,
            cancellationToken);
    }

    public async Task<DashboardGreeting> BuildGreetingAsync(
        CurrentUserScope scope,
        Guid? currentTermId,
        DashboardCounts? counts,
        DashboardPending? pending,
        CancellationToken cancellationToken)
    {
        var greeting = GetTimeGreeting();
        var greetingTitle = string.IsNullOrWhiteSpace(scope.DisplayName)
            ? greeting
            : L("Dashboard.Greeting.Title", scope.DisplayName, greeting);
        var isManager = scope.IsInRole(SystemRoles.SuperAdmin) ||
                        scope.IsInRole(SystemRoles.AcademicAdmin) ||
                        scope.IsInRole(SystemRoles.CollegeAdmin) ||
                        scope.IsInRole(SystemRoles.Leader) ||
                        scope.IsInRole(SystemRoles.Counselor);

        if (!isManager && scope.IsInRole(SystemRoles.Student))
        {
            var student = await db.Students.AsNoTracking()
                .Where(x => x.UserId == scope.UserId)
                .Select(x => new { x.Id, x.AdministrativeClassId })
                .FirstOrDefaultAsync(cancellationToken);
            if (student is null)
                return new DashboardGreeting("Student", greetingTitle, L("Dashboard.Student.Unbound.Subtitle"), L("Dashboard.Student.Label"), L("Dashboard.Student.Unbound.Narrative"), []);

            var rosterTaskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, student.Id);
            var currentTasks = db.TeachingTasks.AsNoTracking().Where(task =>
                currentTermId.HasValue &&
                task.AcademicTermId == currentTermId.Value &&
                task.Status == TeachingTaskStatus.Published &&
                rosterTaskIds.Contains(task.Id));
            var taskWorkload = await currentTasks.Select(task => new
            {
                task.CourseId,
                Credits = task.Course!.Credits,
                IsClassAssigned = task.Classes.Any(item =>
                    item.AdministrativeClassId == student.AdministrativeClassId)
            }).ToListAsync(cancellationToken);
            var currentCourses = taskWorkload.DistinctBy(x => x.CourseId).ToList();
            var courseCount = currentCourses.Count;
            var courseCredits = currentCourses.Sum(x => x.Credits);
            var classAssignedCount = taskWorkload.Count(x => x.IsClassAssigned);
            var selfSelectedCount = taskWorkload.Count - classAssignedCount;
            var publishedGrades = db.GradeRecords.AsNoTracking().Where(x =>
                x.StudentId == student.Id &&
                (x.PublishedAt != null ||
                 x.GradeSheet!.Status == GradeSheetStatus.Published) &&
                currentTermId.HasValue &&
                x.GradeSheet!.TeachingTask!.AcademicTermId == currentTermId.Value);
            var grades = await publishedGrades.GroupBy(x => x.StudentId)
                .Select(g => new
                {
                    Count = g.Count(),
                    Average = g.Average(x => x.ExamStatus == GradeExamStatus.Normal ? x.TotalScore : null),
                    Failed = g.Count(x => x.ExamStatus == GradeExamStatus.Normal &&
                        (x.IsPassed == false || x.IsPassed == null && x.TotalScore.HasValue && x.TotalScore < 60))
                }).SingleOrDefaultAsync(cancellationToken);
            var gradeCount = grades?.Count ?? 0;
            var average = grades?.Average;
            var failed = grades?.Failed ?? 0;

            var subtitle = failed > 0
                ? L("Dashboard.Student.Subtitle.Failed", failed)
                : courseCount > 0
                    ? L("Dashboard.Student.Subtitle.Active", courseCount, courseCredits)
                    : L("Dashboard.Student.Subtitle.Empty");
            var narrative = courseCount == 0
                ? L("Dashboard.Student.Narrative.Empty")
                : failed > 0
                    ? L("Dashboard.Student.Narrative.Failed", courseCount, classAssignedCount, failed)
                    : gradeCount > 0
                        ? L("Dashboard.Student.Narrative.Published", courseCount, gradeCount)
                        : L("Dashboard.Student.Narrative.Pending", courseCount, classAssignedCount, selfSelectedCount);
            return new DashboardGreeting("Student", greetingTitle, subtitle, L("Dashboard.Student.Label"), narrative,
            [
                new DashboardGreetingInsight(L("Dashboard.Student.Insight.Courses"), L("Dashboard.Unit.Courses", courseCount), L("Dashboard.Unit.Credits", courseCredits), "calm"),
                new DashboardGreetingInsight(L("Dashboard.Student.Insight.Published"), L("Dashboard.Unit.Courses", gradeCount), average.HasValue ? L("Dashboard.Student.Average", average.Value) : L("Dashboard.Student.AwaitingGrades"), "calm"),
                new DashboardGreetingInsight(L("Dashboard.Student.Insight.Attention"), L("Dashboard.Unit.Courses", failed), failed > 0 ? L("Dashboard.Student.Attention.Required") : L("Dashboard.Student.Attention.None"), failed > 0 ? "attention" : "positive")
            ]);
        }

        if (!isManager && scope.IsInRole(SystemRoles.Teacher))
        {
            var teacherId = await db.Teachers.AsNoTracking()
                .Where(x => x.UserId == scope.UserId && x.Status == TeacherStatus.Active)
                .Select(x => (Guid?)x.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (!teacherId.HasValue)
                return new DashboardGreeting("Teacher", greetingTitle, L("Dashboard.Teacher.Unbound.Subtitle"), L("Dashboard.Teacher.Label"), L("Dashboard.Teacher.Unbound.Narrative"), []);

            var tasks = db.TeachingTasks.AsNoTracking().Where(x =>
                currentTermId.HasValue && x.AcademicTermId == currentTermId.Value &&
                x.Teachers.Any(t => t.TeacherId == teacherId.Value));
            var workload = await tasks.GroupBy(x => x.AcademicTermId)
                .Select(g => new
                {
                    Classes = g.Count(),
                    Hours = g.Sum(x => x.WeeklyHours * (x.EndWeek - x.StartWeek + 1))
                }).SingleOrDefaultAsync(cancellationToken);
            var teachingClasses = workload?.Classes ?? 0;
            var estimatedHours = workload?.Hours ?? 0;
            var gradeSheets = db.GradeSheets.AsNoTracking().Where(x =>
                x.TeachingTask!.Teachers.Any(t => t.TeacherId == teacherId.Value) &&
                currentTermId.HasValue && x.TeachingTask.AcademicTermId == currentTermId.Value);
            var sheets = await gradeSheets.GroupBy(x => x.TeachingTask!.AcademicTermId)
                .Select(g => new
                {
                    Pending = g.Count(x => x.Status == GradeSheetStatus.Draft || x.Status == GradeSheetStatus.Returned),
                    Submitted = g.Count(x => x.Status == GradeSheetStatus.Submitted)
                }).SingleOrDefaultAsync(cancellationToken);
            var pendingGrades = sheets?.Pending ?? 0;
            var submittedGrades = sheets?.Submitted ?? 0;
            var subtitle = pendingGrades > 0
                ? L("Dashboard.Teacher.Subtitle.Pending", pendingGrades)
                : teachingClasses > 0
                    ? L("Dashboard.Teacher.Subtitle.Active", teachingClasses, estimatedHours)
                    : L("Dashboard.Teacher.Subtitle.Empty");
            var narrative = pendingGrades > 0
                ? L("Dashboard.Teacher.Narrative.Pending", teachingClasses, estimatedHours, pendingGrades)
                : L("Dashboard.Teacher.Narrative.Clear", teachingClasses, estimatedHours);
            return new DashboardGreeting("Teacher", greetingTitle, subtitle, L("Dashboard.Teacher.Label"), narrative,
            [
                new DashboardGreetingInsight(L("Dashboard.Teacher.Insight.Classes"), L("Dashboard.Unit.Classes", teachingClasses), L("Dashboard.Unit.Hours", estimatedHours), "calm"),
                new DashboardGreetingInsight(L("Dashboard.Teacher.Insight.Pending"), L("Dashboard.Unit.Sheets", pendingGrades), pendingGrades > 0 ? L("Dashboard.Teacher.Pending.Required") : L("Dashboard.Teacher.Pending.None"), pendingGrades > 0 ? "attention" : "positive"),
                new DashboardGreetingInsight(L("Dashboard.Teacher.Insight.Review"), L("Dashboard.Unit.Sheets", submittedGrades), submittedGrades > 0 ? L("Dashboard.Teacher.Review.Pending") : L("Dashboard.Teacher.Review.None"), "calm")
            ]);
        }

        var actionable = pending is null ? 0 : pending.TeacherApplications + pending.GradeSheets +
            pending.CourseAdjustments + pending.StudentStatusChanges + pending.GradeModifications +
            pending.ClassroomReservations + pending.GeneralApprovals;
        var taskCount = counts?.TeachingTasks ?? 0;
        var scheduledCount = counts?.ScheduledTeachingTasks ?? 0;
        var subtitleForManager = actionable > 0
            ? L("Dashboard.Manager.Subtitle.Pending", actionable)
            : taskCount > 0
                ? L("Dashboard.Manager.Subtitle.Active", taskCount)
                : L("Dashboard.Manager.Subtitle.Empty");
        var managerNarrative = actionable > 0
            ? L("Dashboard.Manager.Narrative.Pending", taskCount, scheduledCount, actionable)
            : L("Dashboard.Manager.Narrative.Clear", taskCount, scheduledCount);
        return new DashboardGreeting("Manager", greetingTitle, subtitleForManager, L("Dashboard.Manager.Label"), managerNarrative,
        [
            new DashboardGreetingInsight(L("Dashboard.Manager.Insight.Pending"), L("Dashboard.Unit.Items", actionable), actionable > 0 ? L("Dashboard.Manager.Pending.Required") : L("Dashboard.Manager.Pending.None"), actionable > 0 ? "attention" : "positive"),
            new DashboardGreetingInsight(L("Dashboard.Manager.Insight.Classes"), L("Dashboard.Unit.Classes", taskCount), L("Dashboard.Manager.Scale"), "calm"),
            new DashboardGreetingInsight(L("Dashboard.Manager.Insight.Scheduled"), L("Dashboard.Unit.Classes", scheduledCount), taskCount > 0 ? L("Dashboard.Manager.Coverage", Math.Round(scheduledCount * 100d / taskCount)) : L("Dashboard.Manager.AwaitingTasks"), "calm")
        ]);
    }

    private string GetTimeGreeting()
    {
        var hour = DateTime.UtcNow.AddHours(8).Hour;
        return hour < 11 ? L("Dashboard.Greeting.Morning") : hour < 14 ? L("Dashboard.Greeting.Noon") : hour < 18 ? L("Dashboard.Greeting.Afternoon") : L("Dashboard.Greeting.Evening");
    }
}
