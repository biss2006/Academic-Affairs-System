using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Policy = AppPermissions.UsersManage)]
[Route("api/users")]
public sealed class UsersController(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    IAppCache cache) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<UserListItem>>> GetUsers(
        int page = 1,
        int pageSize = 20,
        string? keyword = null,
        string? roleName = null,
        Guid? collegeId = null,
        bool? isEnabled = null,
        bool? hasLoggedIn = null,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        // Connector/NET 10.0.9 currently has a provider-side command creation
        // failure with this Identity query on EF Core 10.0.11. Keep the normal
        // LINQ path for SQLite/tests and bypass only this affected MySQL read.
        if (db.Database.ProviderName?.Contains("MySql", StringComparison.OrdinalIgnoreCase) == true)
            return Ok(await GetUsersFromMySqlAsync(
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
        return Ok(new PagedResult<UserListItem>(items, total, page, pageSize));
    }

    private async Task<PagedResult<UserListItem>> GetUsersFromMySqlAsync(
        int page,
        int pageSize,
        string? keyword,
        string? roleName,
        Guid? collegeId,
        bool? isEnabled,
        bool? hasLoggedIn,
        CancellationToken cancellationToken)
    {
        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(keyword))
            clauses.Add("(" +
                "u.`UserName` LIKE CONCAT('%', @keyword, '%') OR " +
                "u.`DisplayName` LIKE CONCAT('%', @keyword, '%') OR " +
                "u.`StaffNumber` LIKE CONCAT('%', @keyword, '%') OR " +
                "EXISTS (SELECT 1 FROM `AspNetUserRoles` ur " +
                "JOIN `AspNetRoles` r ON ur.`RoleId` = r.`Id` " +
                "WHERE ur.`UserId` = u.`Id` AND r.`Name` LIKE CONCAT('%', @keyword, '%')))" );
        if (!string.IsNullOrWhiteSpace(roleName))
            clauses.Add("EXISTS (SELECT 1 FROM `AspNetUserRoles` ur " +
                "JOIN `AspNetRoles` r ON ur.`RoleId` = r.`Id` " +
                "WHERE ur.`UserId` = u.`Id` AND r.`Name` = @roleName)");
        if (collegeId.HasValue) clauses.Add("u.`CollegeId` = @collegeId");
        if (isEnabled.HasValue) clauses.Add("u.`IsEnabled` = @isEnabled");
        if (hasLoggedIn.HasValue) clauses.Add(hasLoggedIn.Value
            ? "u.`LastLoginAt` IS NOT NULL" : "u.`LastLoginAt` IS NULL");
        var where = clauses.Count == 0 ? string.Empty : " WHERE " + string.Join(" AND ", clauses);

        var connection = (MySqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);
        try
        {
            await using var countCommand = CreateCommand(
                connection, "SELECT COUNT(*) FROM `AspNetUsers` u" + where,
                keyword, roleName, collegeId, isEnabled);
            var total = Convert.ToInt32(await countCommand.ExecuteScalarAsync(cancellationToken));

            await using var usersCommand = CreateCommand(connection,
                "SELECT u.`Id`, u.`UserName`, u.`DisplayName`, u.`StaffNumber`, u.`CollegeId`, " +
                "u.`IsEnabled`, u.`LastLoginAt`, u.`CreatedAt` FROM `AspNetUsers` u" + where +
                " ORDER BY u.`UserName`, u.`Id` LIMIT @take OFFSET @skip",
                keyword, roleName, collegeId, isEnabled);
            usersCommand.Parameters.AddWithValue("@take", pageSize);
            usersCommand.Parameters.AddWithValue("@skip", (page - 1) * pageSize);
            var users = new List<UserListItem>();
            await using (var reader = await usersCommand.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    var id = reader.GetGuid(0);
                    users.Add(new UserListItem(id, reader.GetString(1), reader.GetString(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        reader.IsDBNull(4) ? null : reader.GetGuid(4),
                        Convert.ToBoolean(reader.GetValue(5)),
                        reader.IsDBNull(6) ? null : reader.GetDateTime(6),
                        reader.GetDateTime(7), Array.Empty<string>(),
                        Array.Empty<CounselorClassSummary>()));
                }
            }

            var rolesByUser = new Dictionary<Guid, List<string>>();
            if (users.Count > 0)
            {
                await using var rolesCommand = new MySqlCommand(
                    "SELECT ur.`UserId`, r.`Name` FROM `AspNetUserRoles` ur " +
                    "JOIN `AspNetRoles` r ON ur.`RoleId` = r.`Id` WHERE ur.`UserId` IN (" +
                    string.Join(", ", users.Select((_, index) => "@user" + index)) + ")", connection);
                foreach (var (user, index) in users.Select((user, index) => (user, index)))
                    rolesCommand.Parameters.AddWithValue("@user" + index, user.Id);
                await using var roleReader = await rolesCommand.ExecuteReaderAsync(cancellationToken);
                while (await roleReader.ReadAsync(cancellationToken))
                {
                    var userId = roleReader.GetGuid(0);
                    if (!rolesByUser.TryGetValue(userId, out var roles)) rolesByUser[userId] = roles = [];
                    roles.Add(roleReader.GetString(1));
                }
            }
            var counselorClassesByUser = await LoadCounselorClassesByUserAsync(
                users.Select(x => x.Id).ToArray(),
                cancellationToken);
            var items = users.Select(user => user with
            {
                Roles = rolesByUser.GetValueOrDefault(user.Id, []).OrderBy(x => x).ToArray(),
                CounselorClasses = counselorClassesByUser.GetValueOrDefault(
                    user.Id,
                    Array.Empty<CounselorClassSummary>())
            }).ToArray();
            return new PagedResult<UserListItem>(items, total, page, pageSize);
        }
        finally
        {
            await connection.CloseAsync();
        }
    }

    private static MySqlCommand CreateCommand(
        MySqlConnection connection, string sql, string? keyword, string? roleName,
        Guid? collegeId, bool? isEnabled)
    {
        var command = new MySqlCommand(sql, connection);
        if (!string.IsNullOrWhiteSpace(keyword)) command.Parameters.AddWithValue("@keyword", keyword.Trim());
        if (!string.IsNullOrWhiteSpace(roleName)) command.Parameters.AddWithValue("@roleName", roleName.Trim());
        if (collegeId.HasValue) command.Parameters.AddWithValue("@collegeId", collegeId.Value);
        if (isEnabled.HasValue) command.Parameters.AddWithValue("@isEnabled", isEnabled.Value);
        return command;
    }

    [HttpGet("roles")]
    public async Task<ActionResult<object>> GetRoles(CancellationToken cancellationToken)
    {
        var persistedRoles = await roleManager.Roles.AsNoTracking()
            .ToDictionaryAsync(x => x.Name!, StringComparer.OrdinalIgnoreCase, cancellationToken);
        return Ok(RolePermissionCatalog.Roles.Values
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

    [HttpGet("counselor-class-options")]
    public async Task<ActionResult<PagedResult<CounselorClassOption>>> GetCounselorClassOptions(
        Guid collegeId,
        string? keyword = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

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
        return Ok(new PagedResult<CounselorClassOption>(items, total, page, pageSize));
    }

    [HttpGet("{id:guid}/counselor-classes")]
    public async Task<ActionResult> GetCounselorClasses(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(x => x.Id == id, cancellationToken))
            return NotFound();

        return Ok(await db.AdministrativeClasses.AsNoTracking()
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

    [HttpPost]
    public async Task<ActionResult> Create(
        CreateUserRequest request,
        CancellationToken cancellationToken)
    {
        var roles = request.Roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = ValidateRoles(roles);
        if (invalidRoles is not null) return invalidRoles;
        var staffNumber = Normalize(request.StaffNumber);
        var counselorClasses = await ResolveCounselorClassesAsync(
            roles,
            request.CollegeId,
            request.CounselorClassIds,
            null,
            cancellationToken);
        if (counselorClasses.Error is not null) return counselorClasses.Error;
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var profiles = await ResolveProfilesAsync(staffNumber, roles);
                if (profiles.Error is not null) return profiles.Error;

                var user = new ApplicationUser
                {
                    UserName = request.UserName.Trim(),
                    DisplayName = request.DisplayName.Trim(),
                    StaffNumber = staffNumber,
                    CollegeId = request.CollegeId,
                    LockoutEnabled = true,
                    IsEnabled = true
                };
                var result = await userManager.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                    return IdentityValidationProblem(result);

                result = await userManager.AddToRolesAsync(user, roles);
                if (!result.Succeeded)
                    return IdentityValidationProblem(result);

                if (profiles.Teacher is not null)
                    profiles.Teacher.UserId = user.Id;
                if (profiles.Student is not null)
                    profiles.Student.UserId = user.Id;
                ApplyCounselorAssignments(
                    user,
                    roles,
                    request.CounselorClassIds,
                    counselorClasses.Classes,
                    []);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                await cache.RemoveByTagAsync(AppCacheTags.BaseData, cancellationToken);
                return CreatedAtAction(
                    nameof(GetUsers),
                    new { id = user.Id },
                    new { user.Id });
            },
            cancellationToken);
    }

    [HttpPut("{id:guid}/status")]
    public async Task<IActionResult> SetStatus(Guid id, SetUserStatusRequest request)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return NotFound();
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString() &&
            !request.IsEnabled)
            return ValidationProblem(SharedResourceText.Get("Users.Messages.CannotDisableCurrentAccount"));

        user.IsEnabled = request.IsEnabled;
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded) return IdentityValidationProblem(result);
        result = await userManager.UpdateSecurityStampAsync(user);
        return result.Succeeded ? NoContent() : IdentityValidationProblem(result);
    }

    [HttpPut("{id:guid}/roles")]
    public async Task<IActionResult> SetRoles(
        Guid id,
        SetRolesRequest request,
        CancellationToken cancellationToken)
    {
        var roles = request.Roles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var invalidRoles = ValidateRoles(roles);
        if (invalidRoles is not null) return invalidRoles;
        var staffNumber = Normalize(request.StaffNumber);
        var counselorClasses = await ResolveCounselorClassesAsync(
            roles,
            request.CollegeId,
            request.CounselorClassIds,
            id,
            cancellationToken);
        if (counselorClasses.Error is not null) return counselorClasses.Error;
        return await db.ExecuteInRetriableTransactionAsync<IActionResult>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var user = await userManager.FindByIdAsync(id.ToString());
                if (user is null) return NotFound();
                var profiles = await ResolveProfilesAsync(
                    staffNumber,
                    roles,
                    user.Id);
                if (profiles.Error is not null) return profiles.Error;

                var existing = await userManager.GetRolesAsync(user);
                if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString() &&
                    existing.Contains(SystemRoles.SuperAdmin) &&
                    !roles.Contains(
                        SystemRoles.SuperAdmin,
                        StringComparer.OrdinalIgnoreCase))
                {
                    return ValidationProblem(
                        SharedResourceText.Get("Users.Messages.CannotRemoveCurrentSuperAdminRole"));
                }

                user.StaffNumber = staffNumber;
                user.CollegeId = request.CollegeId;
                var updateResult = await userManager.UpdateAsync(user);
                if (!updateResult.Succeeded)
                    return IdentityValidationProblem(updateResult);
                var removeResult = await userManager.RemoveFromRolesAsync(
                    user,
                    existing.Except(roles, StringComparer.OrdinalIgnoreCase));
                if (!removeResult.Succeeded)
                    return IdentityValidationProblem(removeResult);
                var addResult = await userManager.AddToRolesAsync(
                    user,
                    roles.Except(existing, StringComparer.OrdinalIgnoreCase));
                if (!addResult.Succeeded)
                    return IdentityValidationProblem(addResult);

                var linkedTeachers = await db.Teachers
                    .Where(x => x.UserId == id)
                    .ToListAsync();
                var linkedStudents = await db.Students
                    .Where(x => x.UserId == id)
                    .ToListAsync();
                var linkedClasses = await db.AdministrativeClasses
                    .Where(x => x.CounselorUserId == id)
                    .ToListAsync(cancellationToken);
                if (!roles.Contains(
                        SystemRoles.Teacher,
                        StringComparer.OrdinalIgnoreCase))
                    foreach (var teacher in linkedTeachers)
                        teacher.UserId = null;
                if (!roles.Contains(
                        SystemRoles.Student,
                        StringComparer.OrdinalIgnoreCase))
                    foreach (var student in linkedStudents)
                        student.UserId = null;
                if (profiles.Teacher is not null)
                    profiles.Teacher.UserId = id;
                if (profiles.Student is not null)
                    profiles.Student.UserId = id;
                ApplyCounselorAssignments(
                    user,
                    roles,
                    request.CounselorClassIds,
                    counselorClasses.Classes,
                    linkedClasses);
                await db.SaveChangesAsync(cancellationToken);
                var stampResult = await userManager.UpdateSecurityStampAsync(user);
                if (!stampResult.Succeeded)
                    return IdentityValidationProblem(stampResult);
                await transaction.CommitAsync(cancellationToken);
                await cache.RemoveByTagAsync(AppCacheTags.BaseData, cancellationToken);
                return NoContent();
            },
            cancellationToken);
    }

    private ActionResult? ValidateRoles(IReadOnlyCollection<string> roles)
    {
        if (roles.Count == 0) return ValidationProblem(SharedResourceText.Get("Users.Messages.RoleRequired"));
        var invalidRoles = roles
            .Except(SystemRoles.All, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return invalidRoles.Length == 0
            ? null
            : ValidationProblem(SharedResourceText.Get("Users.Messages.InvalidRoles", string.Join(", ", invalidRoles)));
    }

    private async Task<(Teacher? Teacher, Student? Student, ActionResult? Error)>
        ResolveProfilesAsync(
            string? staffNumber,
            IReadOnlyCollection<string> roles,
            Guid? currentUserId = null)
    {
        var needsTeacher = roles.Contains(
            SystemRoles.Teacher,
            StringComparer.OrdinalIgnoreCase);
        var needsStudent = roles.Contains(
            SystemRoles.Student,
            StringComparer.OrdinalIgnoreCase);
        if (!needsTeacher && !needsStudent) return (null, null, null);
        if (string.IsNullOrWhiteSpace(staffNumber))
            return (null, null, ValidationProblem(SharedResourceText.Get("Users.Messages.TeacherOrStudentNumberRequired")));

        Teacher? teacher = null;
        Student? student = null;
        if (needsTeacher)
        {
            teacher = await db.Teachers.SingleOrDefaultAsync(
                x => x.TeacherNumber == staffNumber);
            if (teacher is null)
                return (null, null, ValidationProblem(SharedResourceText.Get("Users.Messages.TeacherRecordNotFound")));
            if (teacher.UserId.HasValue && teacher.UserId != currentUserId)
                return (null, null, ConflictProblem(SharedResourceText.Get("Users.Messages.TeacherLinkedElsewhere")));
        }
        if (needsStudent)
        {
            student = await db.Students.SingleOrDefaultAsync(
                x => x.StudentNumber == staffNumber);
            if (student is null)
                return (null, null, ValidationProblem(SharedResourceText.Get("Users.Messages.StudentRecordNotFound")));
            if (student.UserId.HasValue && student.UserId != currentUserId)
                return (null, null, ConflictProblem(SharedResourceText.Get("Users.Messages.StudentLinkedElsewhere")));
        }

        return (teacher, student, null);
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

    private async Task<(List<AdministrativeClass> Classes, ActionResult? Error)>
        ResolveCounselorClassesAsync(
            IReadOnlyCollection<string> roles,
            Guid? collegeId,
            IReadOnlyCollection<Guid>? requestedClassIds,
            Guid? currentUserId,
            CancellationToken cancellationToken)
    {
        var hasCounselorRole = roles.Contains(
            SystemRoles.Counselor,
            StringComparer.OrdinalIgnoreCase);
        if (requestedClassIds is null && (!hasCounselorRole || !currentUserId.HasValue))
            return ([], null);

        var classIds = requestedClassIds is null
            ? await db.AdministrativeClasses.AsNoTracking()
                .Where(x => x.CounselorUserId == currentUserId)
                .Select(x => x.Id)
                .ToArrayAsync(cancellationToken)
            : requestedClassIds.Distinct().ToArray();
        if (!hasCounselorRole && classIds.Length > 0)
            return ([], ValidationProblem(SharedResourceText.Get("Users.Messages.CounselorRequiredForClassScope")));
        if (classIds.Length == 0) return ([], null);

        var classes = await db.AdministrativeClasses
            .Include(x => x.Major)
            .Where(x => classIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (classes.Count != classIds.Length)
            return ([], ValidationProblem(SharedResourceText.Get("Users.Messages.InvalidAdministrativeClasses")));
        if (collegeId.HasValue && classes.Any(x => x.Major!.CollegeId != collegeId.Value))
            return ([], ValidationProblem(SharedResourceText.Get("Users.Messages.CounselorClassesOutsideCollege")));

        var occupied = classes
            .Where(x => x.CounselorUserId.HasValue &&
                        x.CounselorUserId != currentUserId)
            .Select(x => x.Name)
            .OrderBy(x => x)
            .ToArray();
        if (occupied.Length > 0)
            return ([], ConflictProblem(
                SharedResourceText.Get("Users.Counselors.ClassesAlreadyAssigned", string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), occupied))));

        return (classes, null);
    }

    private static void ApplyCounselorAssignments(
        ApplicationUser user,
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<Guid>? requestedClassIds,
        IReadOnlyCollection<AdministrativeClass> requestedClasses,
        IReadOnlyCollection<AdministrativeClass> currentlyLinkedClasses)
    {
        var hasCounselorRole = roles.Contains(
            SystemRoles.Counselor,
            StringComparer.OrdinalIgnoreCase);
        if (!hasCounselorRole)
        {
            foreach (var administrativeClass in currentlyLinkedClasses)
            {
                administrativeClass.CounselorUserId = null;
                administrativeClass.CounselorName = null;
            }
            return;
        }

        // A null value keeps existing assignments for backwards-compatible API clients.
        if (requestedClassIds is null) return;
        var selectedIds = requestedClassIds.ToHashSet();
        foreach (var administrativeClass in currentlyLinkedClasses
                     .Where(x => !selectedIds.Contains(x.Id)))
        {
            administrativeClass.CounselorUserId = null;
            administrativeClass.CounselorName = null;
        }
        foreach (var administrativeClass in requestedClasses)
        {
            administrativeClass.CounselorUserId = user.Id;
            administrativeClass.CounselorName = user.DisplayName;
        }
    }

    private ActionResult IdentityValidationProblem(IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(error.Code, error.Description);
        return ValidationProblem(ModelState);
    }

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("Users.Messages.AccountLinkConflict"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record CreateUserRequest(
    [Required, MaxLength(50)] string UserName,
    [Required, MaxLength(50)] string DisplayName,
    [Required, MinLength(8), MaxLength(100)] string Password,
    [MaxLength(30)] string? StaffNumber,
    Guid? CollegeId,
    [MinLength(1)] string[] Roles,
    Guid[]? CounselorClassIds = null);

public sealed record SetUserStatusRequest(bool IsEnabled);
public sealed record UserListItem(
    Guid Id,
    string UserName,
    string DisplayName,
    string? StaffNumber,
    Guid? CollegeId,
    bool IsEnabled,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<CounselorClassSummary> CounselorClasses);
public sealed record CounselorClassSummary(Guid Id, string Code, string Name, int Grade);
public sealed record CounselorClassOption(
    Guid Id,
    string Code,
    string Name,
    int Grade,
    string MajorName,
    Guid CollegeId,
    string CollegeName,
    Guid? CounselorUserId,
    string? CounselorName);
public sealed record SetRolesRequest(
    [MaxLength(30)] string? StaffNumber,
    Guid? CollegeId,
    [MinLength(1)] string[] Roles,
    Guid[]? CounselorClassIds = null);
