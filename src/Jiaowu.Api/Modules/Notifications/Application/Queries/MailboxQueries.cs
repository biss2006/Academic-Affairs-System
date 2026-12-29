using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;
using Jiaowu.Api.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Queries;

internal sealed class MailboxQueries(AppDbContext db, CurrentUserScope current)
{
    public async Task<NotificationResult> GetNotifications(
        bool? unreadOnly,
        NotificationCategory? category,
        string? keyword,
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (!CursorToken.TryDecode<NotificationCursor>(cursor, out var after))
            return new InvalidCursor(SharedResourceText.Get("Notifications.Messages.InvalidCursor"));
        var userId = current.UserId;
        var culture = AppCultures.Normalize(System.Globalization.CultureInfo.CurrentUICulture.Name);
        var systemSender = SharedResourceText.Get("Notifications.Inbox.SystemSender");
        var source = db.Notifications.AsNoTracking()
            .Where(x => x.UserId == userId);
        if (unreadOnly == true)
            source = source.Where(x => !x.IsRead);
        if (category.HasValue)
            source = source.Where(x => x.Category == category);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            source = source.Where(x =>
                x.Title.Contains(value) ||
                x.Content.Contains(value) ||
                x.Translations.Any(t => t.Culture == culture &&
                    (t.Title.Contains(value) || t.Content.Contains(value))));
        }

        if (after is not null)
        {
            source = source.Where(x => x.CreatedAt < after.CreatedAt ||
                x.CreatedAt == after.CreatedAt && x.Id.CompareTo(after.Id) < 0);
        }

        var rows = await source
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id,
                Title = x.Translations.Where(t => t.Culture == culture).Select(t => t.Title)
                    .FirstOrDefault() ?? x.Title,
                Content = x.Translations.Where(t => t.Culture == culture).Select(t => t.Content)
                    .FirstOrDefault() ?? x.Content,
                x.Category,
                x.IsRead,
                x.LinkUrl,
                SenderName = x.MessageDispatch == null
                    ? systemSender
                    : x.MessageDispatch.SenderName,
                AudienceName = x.MessageDispatch == null
                    ? null
                    : x.MessageDispatch.AudienceName,
                IsManual = x.MessageDispatchId != null,
                x.CreatedAt
            })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();

        var unreadCount = await db.Notifications
            .CountAsync(x => x.UserId == userId && !x.IsRead, cancellationToken);
        var unreadByCategory = await db.Notifications.AsNoTracking()
            .Where(x => x.UserId == userId && !x.IsRead)
            .GroupBy(x => x.Category)
            .Select(x => new { Category = x.Key, Count = x.Count() })
            .ToListAsync(cancellationToken);

        return new Data(new
        {
            Items = items,
            HasMore = hasMore,
            NextCursor = hasMore && last is not null
                ? CursorToken.Encode(new NotificationCursor(last.CreatedAt, last.Id))
                : null,
            PageSize = pageSize,
            UnreadCount = unreadCount,
            UnreadByCategory = unreadByCategory
        });
    }

    public async Task<NotificationResult> GetUnreadCount(CancellationToken cancellationToken)
    {
        var userId = current.UserId;
        var count = await db.Notifications
            .CountAsync(x => x.UserId == userId && !x.IsRead, cancellationToken);
        return new Data(new { Count = count });
    }

    public async Task<NotificationResult> GetSent(
        string? cursor = null,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (!CursorToken.TryDecode<NotificationCursor>(cursor, out var after))
            return new InvalidCursor(SharedResourceText.Get("Notifications.Messages.InvalidSentCursor"));
        var userId = current.UserId;
        var source = db.MessageDispatches.AsNoTracking()
            .Where(x => x.SenderUserId == userId);
        if (after is not null)
        {
            source = source.Where(x => x.CreatedAt < after.CreatedAt ||
                x.CreatedAt == after.CreatedAt && x.Id.CompareTo(after.Id) < 0);
        }
        var rows = await source
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id,
                x.Title,
                x.Content,
                x.Category,
                x.AudienceType,
                x.AudienceName,
                x.RecipientCount,
                x.CreatedAt
            })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return new Data(new
        {
            Items = items,
            HasMore = hasMore,
            NextCursor = hasMore && last is not null
                ? CursorToken.Encode(new NotificationCursor(last.CreatedAt, last.Id))
                : null,
            PageSize = pageSize
        });
    }

    private sealed record NotificationCursor(DateTime CreatedAt, Guid Id);
}
