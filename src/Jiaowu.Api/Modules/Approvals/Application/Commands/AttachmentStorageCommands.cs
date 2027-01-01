using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class AttachmentStorageCommands(AppDbContext db, IConfiguration configuration)
{
    private static Guid SettingId => ApprovalAttachmentStorageSetting.SettingId;

    public async Task<string?> SaveAsync(string provider, CancellationToken ct)
    {
        if (provider is not ("Local" or "S3")) return SharedResourceText.Get("ApprovalAttachmentStorage.Messages.InvalidStorageProvider");
        if (provider == "S3" && !IsS3Configured()) return SharedResourceText.Get("ApprovalAttachmentStorage.Messages.ConfigureS3First");
        var setting = await db.ApprovalAttachmentStorageSettings.SingleOrDefaultAsync(x => x.Id == SettingId, ct);
        if (setting is null)
        {
            setting = new ApprovalAttachmentStorageSetting { Id = SettingId, Provider = provider };
            db.ApprovalAttachmentStorageSettings.Add(setting);
        }
        else { setting.Provider = provider; setting.UpdatedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync(ct);
        return null;
    }

    public bool IsS3Configured() => new[] { "Endpoint", "Region", "Bucket", "AccessKey", "SecretKey" }
        .All(key => !string.IsNullOrWhiteSpace(configuration[$"Attachments:S3:{key}"]));
}
