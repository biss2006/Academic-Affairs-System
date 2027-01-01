using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Modules.Facilities.Application;

internal static class RepairAccess
{
    public static Guid? RepairUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static bool ManagesRepairs(this ClaimsPrincipal user) =>
        user.IsInRole(SystemRoles.SuperAdmin) || user.IsInRole(SystemRoles.AcademicAdmin) ||
        user.IsInRole(SystemRoles.MaintenanceAdmin);
}
