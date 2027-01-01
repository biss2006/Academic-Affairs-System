using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;

namespace Jiaowu.Api.Modules.Personnel.Application.Queries;

internal sealed class UserExportQueries(AppDbContext db, UserManager<ApplicationUser> userManager)
{
    internal async Task<IReadOnlyList<IReadOnlyList<object?>>> ExportAsync(
        string? keyword, string? roleName, Guid? collegeId,
        bool? isEnabled, bool? hasLoggedIn, CancellationToken cancellationToken)
    {
        var colleges = await db.Colleges.AsNoTracking()
            .ToDictionaryAsync(x => x.Id, x => x.Code, cancellationToken);
        var source = userManager.Users.AsNoTracking();
        if (collegeId.HasValue) source = source.Where(user => user.CollegeId == collegeId.Value);
        if (isEnabled.HasValue) source = source.Where(user => user.IsEnabled == isEnabled.Value);
        if (hasLoggedIn.HasValue)
            source = hasLoggedIn.Value
                ? source.Where(user => user.LastLoginAt != null)
                : source.Where(user => user.LastLoginAt == null);
        var users = await source.OrderBy(x => x.UserName).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.UserName, x.DisplayName, x.StaffNumber, x.CollegeId, x.IsEnabled })
            .ToListAsync(cancellationToken);
        var assignments = await (
            from userRole in db.UserRoles.AsNoTracking()
            join role in db.Roles on userRole.RoleId equals role.Id
            where source.Any(user => user.Id == userRole.UserId)
            orderby role.Name
            select new { userRole.UserId, role.Name }).ToListAsync(cancellationToken);
        var rolesByUser = assignments.ToLookup(x => x.UserId, x => x.Name!);
        var normalizedKeyword = keyword?.Trim();
        var normalizedRoleName = roleName?.Trim();
        var rows = new List<IReadOnlyList<object?>>();
        foreach (var user in users)
        {
            var roles = rolesByUser[user.Id];
            if (!string.IsNullOrWhiteSpace(normalizedRoleName) &&
                !roles.Contains(normalizedRoleName, StringComparer.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrWhiteSpace(normalizedKeyword) &&
                !(user.UserName?.Contains(normalizedKeyword, StringComparison.OrdinalIgnoreCase) == true ||
                  user.DisplayName.Contains(normalizedKeyword, StringComparison.OrdinalIgnoreCase) ||
                  user.StaffNumber?.Contains(normalizedKeyword, StringComparison.OrdinalIgnoreCase) == true ||
                  roles.Any(role => role.Contains(normalizedKeyword, StringComparison.OrdinalIgnoreCase)))) continue;
            rows.Add(Row(
                user.UserName, user.DisplayName, string.Empty, user.StaffNumber,
                user.CollegeId.HasValue
                    ? colleges.GetValueOrDefault(user.CollegeId.Value)
                    : null,
                string.Join(SharedResourceText.Get("Exports.Users.RoleSeparator"), roles),
                SharedResourceText.Get(user.IsEnabled ? "Exports.Values.Enabled" : "Exports.Values.Disabled")));
        }
        return rows;
    }

    private static IReadOnlyList<object?> Row(params object?[] values) => values;
}
