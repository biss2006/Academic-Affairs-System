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

internal sealed class DashboardOverviewQuery(AppDbContext db, IStringLocalizer<SharedResource> localizer)
{
    private string L(string key, params object[] arguments) => localizer[key, arguments].Value;

    public async Task<DashboardResponse> GetAsync(CurrentUserScope scope, CancellationToken cancellationToken)
    {
        Guid? restrictedCollegeId = scope.Scope == DataScope.All
            ? null
            : scope.CollegeId ?? Guid.Empty;
        var collegeName = restrictedCollegeId.HasValue &&
                          restrictedCollegeId.Value != Guid.Empty
            ? await db.Colleges.AsNoTracking()
                .Where(x => x.Id == restrictedCollegeId.Value)
                .Select(x => x.Name)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var currentTerm = await db.AcademicTerms
            .AsNoTracking()
            .Where(x => x.IsCurrent)
            .Select(x => new DashboardTerm(
                x.Id,
                x.Name,
                x.StartDate,
                x.EndDate))
            .FirstOrDefaultAsync(cancellationToken);
        var currentTermId = currentTerm?.Id;

        var students = db.Students.AsNoTracking()
            .Where(x =>
                !restrictedCollegeId.HasValue ||
                x.AdministrativeClass!.Major!.CollegeId ==
                restrictedCollegeId.Value);
        var teachers = db.Teachers.AsNoTracking()
            .Where(x =>
                !restrictedCollegeId.HasValue ||
                x.CollegeId == restrictedCollegeId.Value);
        var courses = db.Courses.AsNoTracking()
            .Where(x =>
                !restrictedCollegeId.HasValue ||
                x.CollegeId == restrictedCollegeId.Value);
        var teachingTasks = db.TeachingTasks.AsNoTracking()
            .Where(x =>
                currentTermId.HasValue &&
                x.AcademicTermId == currentTermId.Value &&
                (!restrictedCollegeId.HasValue ||
                 x.Course!.CollegeId == restrictedCollegeId.Value));
        var gradeSheets = db.GradeSheets.AsNoTracking()
            .Where(x =>
                currentTermId.HasValue &&
                x.TeachingTask!.AcademicTermId == currentTermId.Value &&
                (!restrictedCollegeId.HasValue ||
                 x.TeachingTask.Course!.CollegeId ==
                 restrictedCollegeId.Value));
        var enrollments = db.CourseEnrollments.AsNoTracking()
            .Where(x =>
                currentTermId.HasValue &&
                x.Status == CourseEnrollmentStatus.Enrolled &&
                x.CourseSelectionOffering!.CourseSelectionRound!
                    .AcademicTermId == currentTermId.Value &&
                (!restrictedCollegeId.HasValue ||
                 x.CourseSelectionOffering.TeachingTask!.Course!.CollegeId ==
                 restrictedCollegeId.Value));

        var taskStats = currentTermId.HasValue
            ? await teachingTasks.GroupBy(x => x.AcademicTermId)
                .Select(g => new
                {
                    Total = g.Count(),
                    Published = g.Count(x => x.Status == TeachingTaskStatus.Published)
                }).SingleOrDefaultAsync(cancellationToken)
            : null;
        var scheduledTaskCount = currentTermId.HasValue
            ? await db.ScheduleEntries.AsNoTracking()
                .Where(x =>
                    x.SchedulePlan!.AcademicTermId == currentTermId.Value &&
                    x.SchedulePlan.Status == SchedulePlanStatus.Published &&
                    (!restrictedCollegeId.HasValue ||
                     x.TeachingTask!.Course!.CollegeId ==
                     restrictedCollegeId.Value))
                .Select(x => x.TeachingTaskId)
                .Distinct()
                .CountAsync(cancellationToken)
            : 0;
        var sheetStats = currentTermId.HasValue
            ? await gradeSheets.GroupBy(x => x.TeachingTask!.AcademicTermId)
                .Select(g => new
                {
                    Total = g.Count(),
                    Published = g.Count(x => x.Status == GradeSheetStatus.Published),
                    Submitted = g.Count(x => x.Status == GradeSheetStatus.Submitted)
                }).SingleOrDefaultAsync(cancellationToken)
            : null;

        var counts = new DashboardCounts(
            await students.CountAsync(
                x => x.Status == StudentStatus.Active,
                cancellationToken),
            await teachers.CountAsync(
                x => x.Status == TeacherStatus.Active,
                cancellationToken),
            await courses.CountAsync(
                x => x.IsEnabled,
                cancellationToken),
            taskStats?.Total ?? 0,
            taskStats?.Published ?? 0,
            scheduledTaskCount,
            currentTermId.HasValue ? await enrollments.CountAsync(cancellationToken) : 0,
            sheetStats?.Total ?? 0,
            sheetStats?.Published ?? 0,
            sheetStats?.Submitted ?? 0,
            currentTermId.HasValue
                ? await db.CourseSelectionRounds.AsNoTracking().CountAsync(
                    x => x.AcademicTermId == currentTermId.Value &&
                         x.Status == CourseSelectionRoundStatus.Open,
                    cancellationToken)
                : 0);

        var pending = await new DashboardPendingQuery(db).LoadPendingAsync(
            scope,
            restrictedCollegeId,
            cancellationToken);

        return new DashboardResponse(
            BuildAudience(scope, collegeName),
            currentTerm,
            counts,
            pending,
            await new DashboardGreetingQuery(db, localizer).BuildGreetingAsync(scope, currentTermId, counts, pending, cancellationToken),
            DateTime.UtcNow);
    }

    private DashboardAudience BuildAudience(
        CurrentUserScope scope,
        string? collegeName)
    {
        if (scope.IsInRole(SystemRoles.SuperAdmin))
            return new DashboardAudience(
                "System",
                L("Dashboard.Audience.System.Title"),
                L("Dashboard.Audience.AllSchool"),
                L("Dashboard.Audience.System.Description"));
        if (scope.IsInRole(SystemRoles.AcademicAdmin))
            return new DashboardAudience(
                "School",
                L("Dashboard.Audience.School.Title"),
                L("Dashboard.Audience.AllSchool"),
                L("Dashboard.Audience.School.Description"));
        if (scope.IsInRole(SystemRoles.CollegeAdmin))
            return new DashboardAudience(
                "College",
                L("Dashboard.Audience.College.Title"),
                collegeName ?? L("Dashboard.Audience.ThisCollege"),
                L("Dashboard.Audience.College.Description"));
        if (scope.IsInRole(SystemRoles.Leader))
            return new DashboardAudience(
                "Leadership",
                L("Dashboard.Audience.Leadership.Title"),
                L("Dashboard.Audience.AllSchool"),
                L("Dashboard.Audience.Leadership.Description"));
        if (scope.IsInRole(SystemRoles.Counselor))
            return new DashboardAudience(
                "Counselor",
                L("Dashboard.Audience.Counselor.Title"),
                collegeName ?? L("Dashboard.Audience.ManagedClasses"),
                L("Dashboard.Audience.Counselor.Description"));
        return new DashboardAudience(
            "Teaching",
            L("Dashboard.Audience.Teaching.Title"),
            collegeName ?? L("Dashboard.Audience.PersonalTeaching"),
            L("Dashboard.Audience.Teaching.Description"));
    }
}
