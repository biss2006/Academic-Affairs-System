using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Jiaowu.Api.Contracts;

namespace Jiaowu.Api.Modules.Personnel.Application.Queries;

internal sealed partial class UserQueries(AppDbContext db,
    UserManager<ApplicationUser> userManager, RoleManager<ApplicationRole> roleManager)
{
    internal async Task<PeopleResult> GetUsers(
        int page = 1,
        int pageSize = 20,
        string? keyword = null,
        string? roleName = null,
        Guid? collegeId = null,
        bool? isEnabled = null,
        bool? hasLoggedIn = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            return PeopleResult.Invalid(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        // Connector/NET 10.0.9 currently has a provider-side command creation
        // failure with this Identity query on EF Core 10.0.11. Keep the normal
        // LINQ path for SQLite/tests and bypass only this affected MySQL read.
        if (db.Database.ProviderName?.Contains("MySql", StringComparison.OrdinalIgnoreCase) == true)
            return PeopleResult.Found(await GetUsersFromMySqlAsync(
                page, pageSize, keyword, roleName, collegeId, isEnabled,
                hasLoggedIn, cancellationToken));

        var query = userManager.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            query = query.Where(user =>
                user.UserName!.Contains(keyword) ||
                user.DisplayName.Contains(keyword) ||
                (user.StaffNumber != null && user.StaffNumber.Contains(keyword)) ||
                (from userRole in db.UserRoles
                 join role in db.Roles on userRole.RoleId equals role.Id
                 where userRole.UserId == user.Id && role.Name!.Contains(keyword)
                 select role.Id).Any());
        }
        if (!string.IsNullOrWhiteSpace(roleName))
        {
            roleName = roleName.Trim();
            query = query.Where(user =>
                (from userRole in db.UserRoles
                 join candidateRole in db.Roles on userRole.RoleId equals candidateRole.Id
                 where userRole.UserId == user.Id && candidateRole.Name == roleName
                 select userRole.RoleId).Any());
        }
        if (collegeId.HasValue) query = query.Where(user => user.CollegeId == collegeId.Value);
        if (isEnabled.HasValue) query = query.Where(user => user.IsEnabled == isEnabled.Value);
        if (hasLoggedIn.HasValue)
            query = hasLoggedIn.Value
                ? query.Where(user => user.LastLoginAt != null)
                : query.Where(user => user.LastLoginAt == null);

        var total = await query.CountAsync(cancellationToken);
        var users = await query
            .OrderBy(x => x.UserName)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.UserName,
                x.DisplayName,
                x.StaffNumber,
                x.CollegeId,
                x.IsEnabled,
                x.LastLoginAt,
                x.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var userIds = users.Select(x => x.Id).ToArray();
        var roleRows = await (
            from userRole in db.UserRoles.AsNoTracking()
            join role in db.Roles.AsNoTracking() on userRole.RoleId equals role.Id
            where userIds.Contains(userRole.UserId)
            select new { userRole.UserId, RoleName = role.Name! })
            .ToListAsync(cancellationToken);
        var rolesByUser = roleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyCollection<string>)group
                    .Select(x => x.RoleName)
                    .OrderBy(x => x)
                    .ToArray());
        var counselorClassesByUser = await LoadCounselorClassesByUserAsync(
            userIds,
            cancellationToken);

        var items = users.Select(user => new UserListItem(
            user.Id,
            user.UserName ?? string.Empty,
            user.DisplayName,
            user.StaffNumber,
            user.CollegeId,
            user.IsEnabled,
            user.LastLoginAt,
            user.CreatedAt,
            rolesByUser.GetValueOrDefault(user.Id, Array.Empty<string>()),
            counselorClassesByUser.GetValueOrDefault(
                user.Id,
                Array.Empty<CounselorClassSummary>())))
            .ToArray();
        return PeopleResult.Found(new PagedResult<UserListItem>(items, total, page, pageSize));
    }

    internal async Task<PeopleResult> GetRoles(CancellationToken cancellationToken)
    {
        var persistedRoles = await roleManager.Roles.AsNoTracking()
            .ToDictionaryAsync(x => x.Name!, StringComparer.OrdinalIgnoreCase, cancellationToken);
        return PeopleResult.Found(RolePermissionCatalog.Roles.Values
            .OrderByDescending(x => x.DataScope)
            .ThenBy(x => x.DisplayName)
            .Select(definition => new
            {
                definition.Name,
                definition.DisplayName,
                Description = persistedRoles.GetValueOrDefault(definition.Name)?.Description
                              ?? definition.Description,
                DataScope = persistedRoles.GetValueOrDefault(definition.Name)?.DataScope
                            ?? definition.DataScope,
                definition.Privileged,
                Permissions = definition.Permissions.Select(code =>
                {
                    var permission = RolePermissionCatalog.Permissions.Single(x => x.Code == code);
                    return new
                    {
                        permission.Code,
                        permission.Name,
                        permission.Category,
                        permission.Description,
                        permission.Sensitive
                    };
                })
            }));
    }

    internal async Task<PeopleResult> GetCounselorClassOptions(
        Guid collegeId,
        string? keyword = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            return PeopleResult.Invalid(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        var source = db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.IsEnabled && x.Major!.CollegeId == collegeId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.Code.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                x.Major!.Name.Contains(keyword));
        }

        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new CounselorClassOption(
                x.Id,
                x.Code,
                x.Name,
                x.Grade,
                x.Major!.Name,
                x.Major.CollegeId,
                x.Major.College!.Name,
                x.CounselorUserId,
                x.CounselorName))
            .ToListAsync(cancellationToken);
        return PeopleResult.Found(new PagedResult<CounselorClassOption>(items, total, page, pageSize));
    }

    internal async Task<PeopleResult> GetCounselorClasses(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(x => x.Id == id, cancellationToken))
            return PeopleResult.Missing();

        return PeopleResult.Found(await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.CounselorUserId == id)
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.Grade,
                CollegeId = x.Major!.CollegeId,
                CollegeName = x.Major.College!.Name,
                MajorName = x.Major.Name
            })
            .ToListAsync(cancellationToken));
    }

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyCollection<CounselorClassSummary>>>
        LoadCounselorClassesByUserAsync(
            IReadOnlyCollection<Guid> userIds,
            CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
            return new Dictionary<Guid, IReadOnlyCollection<CounselorClassSummary>>();

        var rows = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.CounselorUserId.HasValue &&
                        userIds.Contains(x.CounselorUserId.Value))
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                UserId = x.CounselorUserId!.Value,
                Item = new CounselorClassSummary(x.Id, x.Code, x.Name, x.Grade)
            })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyCollection<CounselorClassSummary>)group
                    .Select(x => x.Item)
                    .ToArray());
    }
}
