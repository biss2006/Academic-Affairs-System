using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;

namespace Jiaowu.Api.Modules.Graduation.Application;

internal static class GraduationAccess
{
    // Both legacy review endpoints limit college administrators even when they hold other roles.
    public static Guid? ReviewCollege(this CurrentUserScope scope) =>
        scope.IsInRole(SystemRoles.CollegeAdmin) ? scope.CollegeId ?? Guid.Empty : scope.RestrictedCollegeId;
}
