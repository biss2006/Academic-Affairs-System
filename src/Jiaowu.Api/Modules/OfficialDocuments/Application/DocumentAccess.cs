using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.OfficialDocuments.Application;

internal sealed class DocumentAccess(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public IQueryable<OfficialDocument> AccessibleDocuments()
    {
        var scope = currentUserDataScope.Current;
        var source = db.OfficialDocuments.AsQueryable();
        var isManager = scope.IsInRole(SystemRoles.SuperAdmin) ||
                        scope.IsInRole(SystemRoles.AcademicAdmin) ||
                        scope.IsInRole(SystemRoles.CollegeAdmin);
        if (scope.IsInRole(SystemRoles.Student) && !isManager)
            return source.Where(x => x.Student!.UserId == scope.UserId);
        if (scope.RestrictedCollegeId.HasValue)
            return source.Where(x =>
                x.Student!.AdministrativeClass!.Major!.CollegeId ==
                scope.RestrictedCollegeId.Value);
        return source;
    }

    public IQueryable<Student> AccessibleStudents()
    {
        var source = db.Students.AsQueryable();
        var collegeId = currentUserDataScope.Current.RestrictedCollegeId;
        return collegeId.HasValue
            ? source.Where(x => x.AdministrativeClass!.Major!.CollegeId == collegeId.Value)
            : source;
    }
}
