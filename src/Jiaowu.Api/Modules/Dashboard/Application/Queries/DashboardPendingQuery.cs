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

        var generalApprovals =
            await db.CourseExemptions.AsNoTracking().CountAsync(
                x => x.Status == ApprovalStatus.Submitted &&
                     (!restrictedCollegeId.HasValue ||
                      x.TeachingTask!.Course!.CollegeId ==
                      restrictedCollegeId.Value),
                cancellationToken) +
            await db.DeferredExams.AsNoTracking().CountAsync(
                x => x.Status == ApprovalStatus.Submitted &&
                     (!restrictedCollegeId.HasValue ||
                      x.TeachingTask!.Course!.CollegeId ==
                      restrictedCollegeId.Value),
                cancellationToken) +
            await db.CourseSubstitutions.AsNoTracking().CountAsync(
                x => x.Status == ApprovalStatus.Submitted &&
                     (!restrictedCollegeId.HasValue ||
                      x.Student!.AdministrativeClass!.Major!.CollegeId ==
                      restrictedCollegeId.Value),
                cancellationToken) +
            await db.AttendanceRecords.AsNoTracking().CountAsync(
                x => x.AppealStatus == AttendanceAppealStatus.Pending &&
                     (!restrictedCollegeId.HasValue ||
                      x.Student!.AdministrativeClass!.Major!.CollegeId ==
                      restrictedCollegeId.Value),
                cancellationToken);

        var classroomReservations = isCollegeManager &&
                                    restrictedCollegeId.HasValue
            ? await db.ClassroomReservations.AsNoTracking().CountAsync(
                x => x.Status == ClassroomReservationStatus.Submitted &&
                     x.ApplicantCollegeId == restrictedCollegeId.Value,
                cancellationToken)
            : 0;

        return new DashboardPending(
            await teacherApplications.CountAsync(cancellationToken),
            await gradeSheets.CountAsync(cancellationToken),
            await courseAdjustments.CountAsync(cancellationToken),
            await studentStatusChanges.CountAsync(cancellationToken),
            await gradeModifications.CountAsync(cancellationToken),
            classroomReservations,
            generalApprovals);
    }
}
