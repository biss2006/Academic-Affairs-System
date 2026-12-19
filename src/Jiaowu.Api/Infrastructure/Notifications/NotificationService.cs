using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Notifications;

/// <summary>
/// Centralized helper to send notifications across the app.
/// </summary>
public static class NotificationService
{
    public static async Task SendAsync(
        AppDbContext db,
        Guid userId,
        NotificationText title,
        NotificationText content,
        string? linkUrl = null,
        CancellationToken cancellationToken = default,
        NotificationCategory category = NotificationCategory.General)
    {
        db.Notifications.Add(NotificationText.Create(userId, title, content, linkUrl, category));
        await db.SaveChangesAsync(cancellationToken);
    }

    public static async Task SendToRoleAsync(
        AppDbContext db,
        string roleName,
        NotificationText title,
        NotificationText content,
        Guid? collegeId = null,
        string? linkUrl = null,
        CancellationToken cancellationToken = default,
        NotificationCategory category = NotificationCategory.General)
    {
        await StageToRoleAsync(db, roleName, title, content, collegeId, linkUrl, cancellationToken, category);
        await db.SaveChangesAsync(cancellationToken);
    }

    internal static async Task StageToRoleAsync(
        AppDbContext db,
        string roleName,
        NotificationText title,
        NotificationText content,
        Guid? collegeId = null,
        string? linkUrl = null,
        CancellationToken cancellationToken = default,
        NotificationCategory category = NotificationCategory.General)
    {
        var query = db.Users
            .Join(
                db.UserRoles,
                user => user.Id,
                userRole => userRole.UserId,
                (user, userRole) => new
                {
                    user.Id,
                    user.IsEnabled,
                    user.CollegeId,
                    userRole.RoleId
                })
            .Join(
                db.Roles,
                item => item.RoleId,
                role => role.Id,
                (item, role) => new
                {
                    item.Id,
                    item.IsEnabled,
                    item.CollegeId,
                    RoleName = role.Name!
                });

        var userIds = query.Where(x =>
            x.RoleName == roleName &&
            x.IsEnabled);

        if (collegeId.HasValue)
        {
            userIds = userIds.Where(x => x.CollegeId == collegeId.Value);
        }

        var ids = await userIds
            .Select(x => x.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
        StageToUserIds(db, ids, title, content, linkUrl, category);
    }

    public static async Task SendToUserIdsAsync(
        AppDbContext db,
        IEnumerable<Guid> userIds,
        NotificationText title,
        NotificationText content,
        string? linkUrl = null,
        CancellationToken cancellationToken = default,
        NotificationCategory category = NotificationCategory.General)
    {
        StageToUserIds(db, userIds, title, content, linkUrl, category);
        await db.SaveChangesAsync(cancellationToken);
    }

    internal static void StageToUserIds(AppDbContext db, IEnumerable<Guid> userIds,
        NotificationText title, NotificationText content, string? linkUrl, NotificationCategory category)
    {
        foreach (var userId in userIds.Distinct())
            db.Notifications.Add(NotificationText.Create(userId, title, content, linkUrl, category));
    }
}
