using Jiaowu.Api.Infrastructure.Localization;
using System.Net.Mail;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal sealed class NotificationSettingsCommands(AppDbContext db, NotificationSettings settings)
{
    public async Task<string?> SaveAsync(NotificationSettingsRequest request, CancellationToken ct)
    {
        var address = request.EmailFromAddress?.Trim() ?? "";
        var name = request.EmailFromName?.Trim() ?? "";
        if (request.EmailEnabled && (!MailAddress.TryCreate(address, out _) || name.Length == 0 ||
            string.IsNullOrWhiteSpace(settings.Defaults.Email.Host) || settings.Defaults.Email.Port is < 1 or > 65535))
            return SharedResourceText.Get("NotificationSettings.Messages.SmtpSettingsRequired");
        if (address.Length > 0 && !MailAddress.TryCreate(address, out _))
            return SharedResourceText.Get("NotificationSettings.Messages.InvalidSenderAddress");
        var item = await db.NotificationSystemSettings.SingleOrDefaultAsync(x => x.Id == NotificationSettings.SettingId, ct);
        if (item is null) { item = settings.CreateDefault(); db.NotificationSystemSettings.Add(item); }
        item.EmailEnabled = request.EmailEnabled;
        item.EmailFromAddress = address;
        item.EmailFromName = name;
        item.MaxAttempts = request.MaxAttempts;
        await db.SaveChangesAsync(ct);
        return null;
    }
}
