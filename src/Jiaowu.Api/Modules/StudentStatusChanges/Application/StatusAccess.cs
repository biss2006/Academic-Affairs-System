using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application;

internal sealed class StatusAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal IQueryable<StudentStatusChange> ScopedChanges()
    {
        var scope = currentUserDataScope.Current;
        var source = db.StudentStatusChanges.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x =>
                (x.OriginalClass != null ? x.OriginalClass.Major!.CollegeId == scope.RestrictedCollegeId :
                x.Student!.AdministrativeClass!.Major!.CollegeId == scope.RestrictedCollegeId) ||
                scope.IsInRole(SystemRoles.CollegeAdmin) && x.Type == StudentStatusChangeType.MajorTransfer && x.TargetClass != null &&
                x.TargetClass.Major!.CollegeId == scope.RestrictedCollegeId &&
                (x.State == StudentStatusChangeState.CollegeApproved || x.State == StudentStatusChangeState.Approved || x.State == StudentStatusChangeState.Rejected));
        if (scope.Scope == DataScope.Class)
            return source.Where(x =>
                (x.OriginalClass != null ? x.OriginalClass.CounselorUserId :
                    x.Student!.AdministrativeClass!.CounselorUserId) == scope.UserId ||
                x.State == StudentStatusChangeState.Approved && x.TargetClass != null && x.TargetClass.CounselorUserId == scope.UserId);
        return scope.IsInRole(SystemRoles.Student)
            ? source.Where(x => x.Student!.UserId == scope.UserId)
            : source.Where(_ => false);
    }

    internal IQueryable<Student> ScopedStudents()
    {
        var scope = currentUserDataScope.Current;
        if (!scope.IsInRole(SystemRoles.Counselor) && !scope.IsInRole(SystemRoles.CollegeAdmin) &&
            !scope.IsInRole(SystemRoles.AcademicAdmin) && !scope.IsInRole(SystemRoles.SuperAdmin))
            return db.Students.Where(_ => false);
        return scope.Scope switch
        {
            DataScope.All => db.Students,
            DataScope.College => db.Students.Where(x => x.AdministrativeClass!.Major!.CollegeId == scope.RestrictedCollegeId),
            DataScope.Class when scope.IsInRole(SystemRoles.Counselor) => db.Students.Where(x => x.AdministrativeClass!.CounselorUserId == scope.UserId),
            _ => db.Students.Where(_ => false)
        };
    }

    internal IQueryable<ExperimentBooking> FollowUpBookings(StudentStatusChange change, DateOnly today)
    {
        var source = db.ExperimentBookings.Where(x => x.StudentId == change.StudentId && x.Status == ExperimentBookingStatus.Booked &&
            x.ExperimentSession!.Status == ExperimentSessionStatus.Scheduled && x.ExperimentSession.SessionDate >= today);
        if (change.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Withdrawal)
        {
            var termStart = change.AffectedTerm!.StartDate;
            return source.Where(x => x.ExperimentProject!.TeachingTask!.AcademicTerm!.StartDate >= termStart);
        }
        return source.Where(x => db.StudentStatusChangeCourseEffects.Any(effect => effect.StudentStatusChangeId == change.Id &&
            effect.TeachingTaskId == x.ExperimentProject!.TeachingTaskId));
    }
}
