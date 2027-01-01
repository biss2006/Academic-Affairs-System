using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed record LeaveAttachmentError(string Message, string Error)
    : ApprovalCommandResult(ApprovalCommandStatus.Invalid, Message);

internal sealed class LeaveAttachmentCommand(
    AppDbContext db, ICurrentUserDataScope scope, ApprovalAttachmentStorage storage, ILogger logger)
{
    internal const string ApprovalType = "StudentLeave";

    public async Task<ApprovalCommandResult> CreateAsync(StudentLeaveType type, DateTimeOffset startAt,
        DateTimeOffset endAt, string reason, IReadOnlyList<IFormFile> files, CancellationToken ct)
    {
        if (!Enum.IsDefined(type) || startAt == default || endAt <= startAt ||
            string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("StudentLeaveAttachments.Messages.InvalidLeaveRequest"));
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return new ApprovalCommandResult(ApprovalCommandStatus.Forbidden);
        var policy = await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == ApprovalType, ct)
            ?? ApprovalAttachmentPolicy.Default(ApprovalType);
        if (files.Sum(x => x.Length) > 104_857_600)
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("StudentLeaveAttachments.Messages.AttachmentsTotalTooLarge"));
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var error = ApprovalAttachmentValidation.Validate(policy, file.FileName, file.Length, i);
            if (error != AttachmentValidationError.None)
                return new LeaveAttachmentError(SharedResourceText.Get("StudentLeaveAttachments.Messages.AttachmentLimits"), error.ToString());
        }
        var provider = await db.ApprovalAttachmentStorageSettings.AsNoTracking()
            .Where(x => x.Id == ApprovalAttachmentStorageSetting.SettingId).Select(x => x.Provider).SingleOrDefaultAsync(ct) ?? "Local";
        var leave = new StudentLeave { StudentId = studentId.Value, Type = type, StartAt = startAt.UtcDateTime,
            EndAt = endAt.UtcDateTime, Reason = reason.Trim() };
        var writtenKeys = new List<string>();
        var saving = false;
        try
        {
            foreach (var file in files)
            {
                var key = Guid.NewGuid().ToString("N");
                await using var source = file.OpenReadStream();
                try { await storage.PutAsync(provider, key, source, ct); }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Attachment write did not complete for storage key {StorageKey}; check for an orphaned remote object.", key);
                    throw;
                }
                writtenKeys.Add(key);
                db.ApprovalAttachments.Add(new ApprovalAttachment { ApprovalType = ApprovalType, ApprovalId = leave.Id,
                    UploadedByUserId = scope.Current.UserId, FileName = file.FileName, Length = file.Length,
                    StorageProvider = provider, StorageKey = key });
            }
            db.StudentLeaves.Add(leave);
            saving = true;
            await db.SaveChangesAsync(ct);
            return new ApprovalCommandResult(ApprovalCommandStatus.Assigned, Id: leave.Id);
        }
        catch
        {
            if (saving)
                logger.LogError("Attachment database save failed or its outcome is unknown for application {LeaveId}; retained storage keys {StorageKeys} for reconciliation.", leave.Id, string.Join(',', writtenKeys));
            else foreach (var key in writtenKeys)
                    try { await storage.DeleteAsync(provider, key, CancellationToken.None); }
                    catch (Exception ex) { logger.LogError(ex, "Failed to remove orphaned attachment {StorageKey}.", key); }
            throw;
        }
    }
}
