using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Graduation.Application;

internal sealed class ClearanceAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    internal IQueryable<GraduationClearanceRecord> ScopedRecords()
    {
        var scope = currentUserDataScope.Current;
        var source = db.GraduationClearanceRecords.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x =>
                x.Student!.AdministrativeClass!.Major!.CollegeId == scope.RestrictedCollegeId);
        if (scope.Scope == DataScope.Class)
            return source.Where(x =>
                x.Student!.AdministrativeClass!.CounselorUserId == scope.UserId);
        return source.Where(_ => false);
    }

    internal bool CanManage(GraduationClearanceRecord record)
    {
        var scope = currentUserDataScope.Current;
        if (scope.IsInRole(SystemRoles.SuperAdmin)) return true;
        var role = record.GraduationClearanceItem!.ResponsibleRole;
        if (role == SystemRoles.AcademicAdmin &&
            scope.IsInRole(SystemRoles.AcademicAdmin)) return true;
        if (role == SystemRoles.CollegeAdmin &&
            scope.IsInRole(SystemRoles.CollegeAdmin))
            return record.Student!.AdministrativeClass!.Major!.CollegeId ==
                   scope.CollegeId;
        return role == SystemRoles.Counselor &&
               scope.IsInRole(SystemRoles.Counselor) &&
               record.Student!.AdministrativeClass!.CounselorUserId == scope.UserId;
    }
}
