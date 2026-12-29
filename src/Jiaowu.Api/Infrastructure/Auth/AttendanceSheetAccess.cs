using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Infrastructure.Auth;

internal static class AttendanceSheetAccess
{
    public static bool CanManage(CurrentUserScope current, TeachingTaskStatus status, bool assigned) =>
        status == TeachingTaskStatus.Published &&
        (current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || assigned);
}
