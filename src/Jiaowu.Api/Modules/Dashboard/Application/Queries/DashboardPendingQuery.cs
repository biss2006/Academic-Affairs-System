using System.Linq.Expressions;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Dashboard.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Dashboard.Application.Queries;

internal sealed class DashboardPendingQuery(AppDbContext db)
{
    public async Task<DashboardPending> LoadPendingAsync(
        CurrentUserScope scope,
        Guid? restrictedCollegeId,
        CancellationToken cancellationToken)
    {
        var isSchoolManager =
            scope.IsInRole(SystemRoles.SuperAdmin) ||
            scope.IsInRole(SystemRoles.AcademicAdmin);
        var isCollegeManager =
            !isSchoolManager && scope.IsInRole(SystemRoles.CollegeAdmin);
        if (!isSchoolManager && !isCollegeManager)
            return new DashboardPending(0, 0, 0, 0, 0, 0, 0);

        var rows = await PendingCounts(isCollegeManager, restrictedCollegeId).ToListAsync(cancellationToken);
        int Total(string category) => rows.Where(x => x.Category == category).Sum(x => x.Count);

        return new DashboardPending(
            Total(nameof(DashboardPending.TeacherApplications)),
            Total(nameof(DashboardPending.GradeSheets)),
            Total(nameof(DashboardPending.CourseAdjustments)),
            Total(nameof(DashboardPending.StudentStatusChanges)),
            Total(nameof(DashboardPending.GradeModifications)),
            Total(nameof(DashboardPending.ClassroomReservations)),
            Total(nameof(DashboardPending.GeneralApprovals)));
    }

    internal IQueryable<PendingCount> PendingCounts(bool isCollegeManager, Guid? restrictedCollegeId)
    {
        var teacherApplications = db.TeacherCourseApplications.AsNoTracking()
            .Where(x =>
                x.Status == TeacherCourseApplicationStatus.Pending &&
                (!restrictedCollegeId.HasValue ||
                 x.Teacher!.CollegeId == restrictedCollegeId.Value));
        var gradeSheets = db.GradeSheets.AsNoTracking()
            .Where(x =>
                x.Status == GradeSheetStatus.Submitted &&
                (!restrictedCollegeId.HasValue ||
                 x.TeachingTask!.Course!.CollegeId ==
                 restrictedCollegeId.Value));
        var courseAdjustments = db.CourseAdjustments.AsNoTracking()
            .Where(x =>
                x.Status == CourseAdjustmentStatus.Submitted &&
                (!restrictedCollegeId.HasValue ||
                 x.TeachingTask!.Course!.CollegeId ==
                 restrictedCollegeId.Value));
        var studentStatusChanges = db.StudentStatusChanges.AsNoTracking()
            .Where(x =>
                x.State == (isCollegeManager
                    ? StudentStatusChangeState.CounselorApproved
                    : StudentStatusChangeState.CollegeApproved) &&
                (!restrictedCollegeId.HasValue ||
                 x.Student!.AdministrativeClass!.Major!.CollegeId ==
                 restrictedCollegeId.Value));
        var gradeModifications = db.GradeModifications.AsNoTracking()
            .Where(x =>
                x.Status == (isCollegeManager
                    ? GradeModificationStatus.TeacherSubmitted
                    : GradeModificationStatus.CollegeApproved) &&
                (!restrictedCollegeId.HasValue ||
                 x.GradeRecord!.GradeSheet!.TeachingTask!.Course!.CollegeId ==
                 restrictedCollegeId.Value));

        var exemptions = db.CourseExemptions.AsNoTracking().Where(x =>
            x.Status == ApprovalStatus.Submitted &&
            (!restrictedCollegeId.HasValue || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId.Value));
        var deferredExams = db.DeferredExams.AsNoTracking().Where(x =>
            x.Status == ApprovalStatus.Submitted &&
            (!restrictedCollegeId.HasValue || x.TeachingTask!.Course!.CollegeId == restrictedCollegeId.Value));
        var substitutions = db.CourseSubstitutions.AsNoTracking().Where(x =>
            x.Status == ApprovalStatus.Submitted &&
            (!restrictedCollegeId.HasValue || x.Student!.AdministrativeClass!.Major!.CollegeId == restrictedCollegeId.Value));
        var appeals = db.AttendanceRecords.AsNoTracking().Where(x =>
            x.AppealStatus == AttendanceAppealStatus.Pending &&
            (!restrictedCollegeId.HasValue || x.Student!.AdministrativeClass!.Major!.CollegeId == restrictedCollegeId.Value));

        // Each source is filtered to one status. Aggregate before UNION ALL so each returns at most one row.
        var counts = CountByStatus(teacherApplications, x => x.Status, nameof(DashboardPending.TeacherApplications))
            .Concat(CountByStatus(gradeSheets, x => x.Status, nameof(DashboardPending.GradeSheets)))
            .Concat(CountByStatus(courseAdjustments, x => x.Status, nameof(DashboardPending.CourseAdjustments)))
            .Concat(CountByStatus(studentStatusChanges, x => x.State, nameof(DashboardPending.StudentStatusChanges)))
            .Concat(CountByStatus(gradeModifications, x => x.Status, nameof(DashboardPending.GradeModifications)))
            .Concat(CountByStatus(exemptions, x => x.Status, nameof(DashboardPending.GeneralApprovals)))
            .Concat(CountByStatus(deferredExams, x => x.Status, nameof(DashboardPending.GeneralApprovals)))
            .Concat(CountByStatus(substitutions, x => x.Status, nameof(DashboardPending.GeneralApprovals)))
            .Concat(CountByStatus(appeals, x => x.AppealStatus, nameof(DashboardPending.GeneralApprovals)));

        if (isCollegeManager && restrictedCollegeId.HasValue)
        {
            var reservations = db.ClassroomReservations.AsNoTracking().Where(x =>
                x.Status == ClassroomReservationStatus.Submitted &&
                x.ApplicantCollegeId == restrictedCollegeId.Value);
            counts = counts.Concat(CountByStatus(reservations, x => x.Status, nameof(DashboardPending.ClassroomReservations)));
        }

        return counts;
    }

    private static IQueryable<PendingCount> CountByStatus<T, TStatus>(
        IQueryable<T> source, Expression<Func<T, TStatus>> status, string category) =>
        source.GroupBy(status).Select(g => new PendingCount { Category = category, Count = g.Count() });

    internal sealed class PendingCount
    {
        public required string Category { get; init; }
        public int Count { get; init; }
    }
}
