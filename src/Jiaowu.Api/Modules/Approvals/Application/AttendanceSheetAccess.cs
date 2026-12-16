using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal static class AttendanceSheetAccess
{
    public static bool CanManage(CurrentUserScope current, TeachingTaskStatus status, bool assigned) =>
        status == TeachingTaskStatus.Published &&
        (current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || assigned);
}
