using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;

namespace Jiaowu.Api.Infrastructure.Auth;

public interface ICurrentUserDataScope
{
    CurrentUserScope Current { get; }
}

public sealed record CurrentUserScope(
    Guid UserId,
    string? DisplayName,
    Guid? CollegeId,
    DataScope Scope,
    IReadOnlySet<string> Roles)
{
    public bool IsInRole(string role) => Roles.Contains(role);

    public bool CanAccessCollege(Guid collegeId) =>
        Scope == DataScope.All ||
        Scope == DataScope.College && CollegeId == collegeId;

    public Guid? RestrictedCollegeId => Scope switch
    {
        DataScope.All => null,
        DataScope.College => CollegeId ?? Guid.Empty,
        _ => Guid.Empty
    };
}

public sealed class CurrentUserDataScope(IHttpContextAccessor httpContextAccessor)
    : ICurrentUserDataScope
{
    public CurrentUserScope Current
    {
        get
        {
            var principal = httpContextAccessor.HttpContext?.User;
            var roles = new HashSet<string>(
                principal?.FindAll(ClaimTypes.Role).Select(x => x.Value) ?? [],
                StringComparer.OrdinalIgnoreCase);

            return new CurrentUserScope(
                ParseGuid(principal?.FindFirstValue(ClaimTypes.NameIdentifier)),
                principal?.FindFirstValue("display_name") ??
                    principal?.FindFirstValue(ClaimTypes.Name),
                ParseNullableGuid(principal?.FindFirstValue("college_id")),
                EffectiveDataScopeResolver.Resolve(roles),
                roles);
        }
    }

    private static Guid ParseGuid(string? value) =>
        Guid.TryParse(value, out var id) ? id : Guid.Empty;

    private static Guid? ParseNullableGuid(string? value) =>
        Guid.TryParse(value, out var id) ? id : null;
}

public static class EffectiveDataScopeResolver
{
    // Specialist roles grant school-wide access in their own domains only.
    public static DataScope Resolve(IEnumerable<string> roles) =>
        RolePermissionCatalog.ResolveDataScope(roles.Where(role =>
            !string.Equals(role, SystemRoles.PhysicalEducationAdmin, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(role, SystemRoles.DormitoryAdmin, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(role, SystemRoles.MaintenanceAdmin, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(role, SystemRoles.StudentAffairsAdmin, StringComparison.OrdinalIgnoreCase)));
}
