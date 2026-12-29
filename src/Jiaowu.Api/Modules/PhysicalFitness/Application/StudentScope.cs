using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;

namespace Jiaowu.Api.Modules.PhysicalFitness.Application;

internal static class StudentScope
{
    internal static IQueryable<Student> AccessibleTo(this IQueryable<Student> source, ICurrentUserDataScope scope)
    {
        var current = scope.Current;
        if (current.IsInRole(SystemRoles.PhysicalEducationAdmin) || current.Scope == DataScope.All) return source;
        if (current.Scope == DataScope.College)
            return source.Where(x => x.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId);
        if (current.Scope == DataScope.Class)
            return source.Where(x => x.AdministrativeClass!.CounselorUserId == current.UserId);
        return source.Where(x => x.UserId == current.UserId);
    }
}
