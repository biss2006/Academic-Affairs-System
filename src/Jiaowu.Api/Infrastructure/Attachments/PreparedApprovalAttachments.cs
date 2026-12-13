using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Attachments;

// Holds newly written objects until the application and attachment metadata are saved together.
public sealed class PreparedApprovalAttachments : IAsyncDisposable
{
    private readonly ApprovalAttachmentStorage storage;
    private readonly ILogger logger;
    private readonly List<(string Provider, string Key)> written = [];
    private bool saveStarted;
    private bool saved;

    public PreparedApprovalAttachments(IConfiguration configuration, IWebHostEnvironment environment, ILogger logger)
    {
        storage = new ApprovalAttachmentStorage(configuration, environment);
        this.logger = logger;
    }

    public Task<string?> PrepareAsync(AppDbContext db, string type, Guid applicationId, Guid userId, IReadOnlyList<IFormFile> files, CancellationToken ct, int existingCount = 0,
        ApprovalAttachmentPolicy? policyOverride = null) =>
        StageAsync(db, type, applicationId, userId, files, ct, item => db.ApprovalAttachments.Add(item), existingCount, policyOverride);

    // Retriable transactions can stage metadata separately and reuse the same stored files on retry.
    internal async Task<string?> StageAsync(AppDbContext db, string type, Guid applicationId, Guid userId,
        IReadOnlyList<IFormFile> files, CancellationToken ct, Action<ApprovalAttachment> add,
        int existingCount = 0, ApprovalAttachmentPolicy? policyOverride = null)
    {
        var policy = policyOverride ?? await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == type, ct)
            ?? ApprovalAttachmentPoliciesController.Default(type);
        if (files.Sum(x => x.Length) > 104_857_600) return SharedResourceText.Get("Approvals.Attachments.TotalSizeLimit");
        for (var i = 0; i < files.Count; i++)
            if (ApprovalAttachmentValidation.Validate(policy, files[i].FileName, files[i].Length, existingCount + i) != AttachmentValidationError.None)
                return SharedResourceText.Get("Approvals.Attachments.InvalidFile");
        var provider = await db.ApprovalAttachmentStorageSettings.AsNoTracking()
            .Where(x => x.Id == ApprovalAttachmentStorageController.SettingId).Select(x => x.Provider).SingleOrDefaultAsync(ct) ?? "Local";
        foreach (var file in files)
        {
            var key = Guid.NewGuid().ToString("N");
            await using var stream = file.OpenReadStream();
            try { await storage.PutAsync(provider, key, stream, ct); }
            catch (Exception ex) { logger.LogWarning(ex, "Attachment write failed for {StorageKey}; check for an orphaned remote object.", key); throw; }
            written.Add((provider, key));
            add(new ApprovalAttachment { ApprovalType = type, ApprovalId = applicationId,
                UploadedByUserId = userId, FileName = file.FileName, Length = file.Length, StorageProvider = provider, StorageKey = key });
        }
        return null;
    }

    // A failure during SaveChanges can have an unknown commit outcome; do not delete
    // objects that might already be referenced by committed database rows.
    public void MarkSaveStarted() => saveStarted = true;
    public void MarkSaved() => saved = true;
    public void MarkSaveRolledBack() => saveStarted = false;

    public async ValueTask DisposeAsync()
    {
        if (saveStarted)
        {
            if (!saved && written.Count > 0)
                logger.LogError("Attachment database save failed or its outcome is unknown; retained storage keys {StorageKeys} for reconciliation.", string.Join(',', written.Select(x => x.Key)));
            return;
        }
        foreach (var (provider, key) in written)
            try { await storage.DeleteAsync(provider, key, CancellationToken.None); }
            catch (Exception ex) { logger.LogError(ex, "Failed to remove orphaned attachment {StorageKey}.", key); }
    }
}
