using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Contracts;
using MySql.Data.MySqlClient;

namespace Jiaowu.Api.Modules.Personnel.Application.Queries;

internal sealed partial class UserQueries
{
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
}
