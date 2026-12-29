using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;
using static Jiaowu.Api.Modules.Notifications.Domain.NotificationRules;
using System.Data;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal sealed class SendCommand(AppDbContext db, CurrentUserScope current, ILogger? logger)
{
    private const int NotificationBatchSize = 300;

    public async Task<NotificationResult> Send(
        SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        var title = request.Title.Trim();
        var content = request.Content.Trim();
        if (title.Length == 0)
            return new Invalid(SharedResourceText.Get("Notifications.Messages.SubjectRequired"));
        if (PlainText(content).Length == 0)
            return new Invalid(SharedResourceText.Get("Notifications.Messages.BodyRequired"));
        if (content.Length > 20000)
            return new Invalid(SharedResourceText.Get("Notifications.Messages.BodyTooLong"));
        var resolver = new AudienceResolver(db, current);
        var resolution = await resolver.ResolveAsync(request, cancellationToken);
        if (resolution is Audience.Rejected rejected) return rejected.Error;
        var audience = (Audience.Resolved)resolution;
        var recipientIds = audience.RecipientIds;

        var dispatch = new MessageDispatch
        {
            SenderUserId = current.UserId,
            SenderName = current.DisplayName ?? "教务用户",
            Title = title,
            Content = content,
            Category = NotificationCategory.General,
            AudienceType = audience.Type,
            AudienceId = audience.Id,
            AudienceName = audience.Name,
            RecipientCount = recipientIds.Count,
            LinkUrl = null
        };
        try
        {
            return await db.ExecuteInRetriableTransactionAsync<NotificationResult>(
                async transaction =>
                {
                    db.MessageDispatches.Add(dispatch);
                    await db.SaveChangesAsync(cancellationToken);
                    db.ChangeTracker.Clear();

                    foreach (var batch in recipientIds.Chunk(NotificationBatchSize))
                    {
                        db.Notifications.AddRange(batch.Select(userId => new Notification
                        {
                            UserId = userId,
                            Title = title,
                            Content = content,
                            Category = NotificationCategory.General,
                            LinkUrl = null,
                            MessageDispatchId = dispatch.Id
                        }));
                        await db.SaveChangesAsync(cancellationToken);
                        db.ChangeTracker.Clear();
                    }

                    await transaction.CommitAsync(cancellationToken);
                    return new Data(new
                    {
                        dispatch.Id,
                        dispatch.AudienceName,
                        dispatch.RecipientCount,
                        dispatch.CreatedAt
                    });
                },
                cancellationToken,
                IsolationLevel.ReadCommitted);
        }
        catch (DbUpdateException exception)
        {
            logger?.LogError(
                exception,
                "Failed to send notification dispatch {DispatchId} to {RecipientCount} recipients.",
                dispatch.Id,
                recipientIds.Count);
            return new SendFailed();
        }
    }
}
