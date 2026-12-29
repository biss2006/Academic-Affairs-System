using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal sealed class ReadCommands(AppDbContext db, CurrentUserScope current)
{
    public async Task<NotificationResult> MarkRead(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = current.UserId;
        var notification = await db.Notifications
            .FirstOrDefaultAsync(
                x => x.Id == id && x.UserId == userId,
                cancellationToken);
        if (notification is null) return new Missing();
        notification.IsRead = true;
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<NotificationResult> MarkAllRead(
        CancellationToken cancellationToken)
    {
        var userId = current.UserId;
        await db.Notifications
            .Where(x => x.UserId == userId && !x.IsRead)
            .ExecuteUpdateAsync(
                updates => updates.SetProperty(x => x.IsRead, true),
                cancellationToken);
        return new Saved();
    }
}
