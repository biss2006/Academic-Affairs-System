using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Infrastructure.Notifications;

public sealed class NotificationSettings(AppDbContext db, IOptions<NotificationDeliveryOptions> options)
{
    public static readonly Guid SettingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public NotificationDeliveryOptions Defaults => options.Value;

    public async Task<NotificationSystemSetting> ReadAsync(CancellationToken ct)
    {
        var existing = await db.NotificationSystemSettings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == SettingId, ct);
        return existing ?? CreateDefault();
    }

    public NotificationSystemSetting CreateDefault() => new() { Id = SettingId, EmailEnabled = Defaults.Email.Enabled,
        EmailFromAddress = Defaults.Email.FromAddress, EmailFromName = Defaults.Email.FromName, MaxAttempts = Defaults.MaxAttempts };

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        if (await db.NotificationSystemSettings.AsNoTracking().AnyAsync(x => x.Id == SettingId, ct)) return;
        var item = CreateDefault();
        db.NotificationSystemSettings.Add(item);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.Entry(item).State = EntityState.Detached;
            if (!await db.NotificationSystemSettings.AsNoTracking().AnyAsync(x => x.Id == SettingId, ct)) throw;
        }
    }
}
