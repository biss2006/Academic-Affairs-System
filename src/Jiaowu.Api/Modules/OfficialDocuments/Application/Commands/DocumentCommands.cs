using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Modules.OfficialDocuments.Application.Commands;

internal sealed record IssuedDocument(Guid Id, string DocumentNumber, bool Reused = false);

internal sealed class DocumentCommands(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    OfficialDocumentService service,
    IOptions<OfficialDocumentOptions> options)
{
    private readonly DocumentAccess access = new(db, currentUserDataScope);

    public async Task<IssuedDocument?> IssueAsync(Guid studentId, OfficialDocumentType type, string? purpose,
        string verificationBaseUrl, CancellationToken cancellationToken)
    {
        if (!await access.AccessibleStudents().AnyAsync(x => x.Id == studentId, cancellationToken))
            return null;

        var document = await service.CreateAsync(
            studentId,
            type,
            purpose,
            currentUserDataScope.Current.UserId,
            currentUserDataScope.Current.DisplayName ?? SharedResourceText.GetDefault("OfficialDocuments.Issuer.Administrator"),
            verificationBaseUrl,
            null,
            cancellationToken);
        db.OfficialDocuments.Add(document);
        await db.SaveChangesAsync(cancellationToken);
        return new IssuedDocument(document.Id, document.DocumentNumber);
    }

    public async Task<IssuedDocument> IssueMineAsync(OfficialDocumentType type, string? requestedPurpose,
        string verificationBaseUrl, CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var studentId = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            throw new OfficialDocumentValidationException(SharedResourceText.Get("OfficialDocuments.Messages.ActiveStudentRequired"));

        var purpose = string.IsNullOrWhiteSpace(requestedPurpose)
            ? null
            : requestedPurpose.Trim();
        var duplicateThreshold = DateTime.UtcNow.AddMinutes(-5);
        var recentDocument = await db.OfficialDocuments.AsNoTracking()
            .Where(x =>
                x.StudentId == studentId.Value &&
                x.Type == type &&
                x.Status == OfficialDocumentStatus.Valid &&
                x.Purpose == purpose &&
                x.IssuedAt >= duplicateThreshold)
            .OrderByDescending(x => x.IssuedAt)
            .Select(x => new { x.Id, x.DocumentNumber })
            .FirstOrDefaultAsync(cancellationToken);
        if (recentDocument is not null)
            return new IssuedDocument(recentDocument.Id, recentDocument.DocumentNumber, true);

        var issuingOffice = await db.BusinessSettings.AsNoTracking().Where(x => x.Id == Jiaowu.Api.Infrastructure.Configuration.BusinessSettingsReader.SettingId)
            .Select(x => x.IssuingOffice).SingleOrDefaultAsync(cancellationToken) ?? options.Value.IssuingOffice;
        var document = await service.CreateAsync(
            studentId.Value,
            type,
            purpose,
            userId,
            SharedResourceText.GetDefault("OfficialDocuments.Issuer.Self", issuingOffice),
            verificationBaseUrl,
            null,
            cancellationToken);
        db.OfficialDocuments.Add(document);
        await db.SaveChangesAsync(cancellationToken);
        return new IssuedDocument(document.Id, document.DocumentNumber);
    }

    public async Task<OfficialDocument?> DownloadAsync(Guid id, string? ipAddress, string userAgent,
        CancellationToken cancellationToken)
    {
        var document = await access.AccessibleDocuments()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (document is null) return null;
        if (document.Status != OfficialDocumentStatus.Valid)
            throw new OfficialDocumentValidationException(SharedResourceText.Get("OfficialDocuments.Messages.InvalidatedOrReplaced"));

        db.OfficialDocumentDownloads.Add(new OfficialDocumentDownload
        {
            OfficialDocumentId = document.Id,
            DownloadedByUserId = currentUserDataScope.Current.UserId,
            IpAddress = ipAddress,
            UserAgent = userAgent
        });
        await db.SaveChangesAsync(cancellationToken);
        return document;
    }

    public async Task<OfficialDocument?> InvalidateAsync(Guid id, string reason, CancellationToken cancellationToken)
    {
        var document = await access.AccessibleDocuments()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (document is null) return null;
        if (document.Status != OfficialDocumentStatus.Valid)
            throw new OfficialDocumentValidationException(SharedResourceText.Get("OfficialDocuments.Messages.DocumentNotValid"));

        document.Status = OfficialDocumentStatus.Invalidated;
        document.InvalidatedAt = DateTime.UtcNow;
        document.InvalidatedByUserId = currentUserDataScope.Current.UserId;
        document.InvalidationReason = reason.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return document;
    }

    public Task<OfficialDocument> ReissueAsync(Guid id, string reason, string? purpose,
        string verificationBaseUrl, CancellationToken cancellationToken) =>
        db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            var original = await access.AccessibleDocuments()
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                ?? throw new OfficialDocumentNotFoundException();
            if (await db.OfficialDocuments.AnyAsync(
                    x => x.ReissuedFromDocumentId == original.Id,
                    cancellationToken))
                throw new OfficialDocumentValidationException(SharedResourceText.Get("OfficialDocuments.Messages.AlreadyReissued"));

            var replacement = await service.CreateAsync(
                original.StudentId,
                original.Type,
                purpose ?? original.Purpose,
                currentUserDataScope.Current.UserId,
                currentUserDataScope.Current.DisplayName ?? SharedResourceText.GetDefault("OfficialDocuments.Issuer.Administrator"),
                verificationBaseUrl,
                original.Id,
                cancellationToken);
            original.Status = OfficialDocumentStatus.Superseded;
            original.InvalidatedAt = DateTime.UtcNow;
            original.InvalidatedByUserId = currentUserDataScope.Current.UserId;
            original.InvalidationReason = reason.Trim();
            db.OfficialDocuments.Add(replacement);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return replacement;
        }, cancellationToken);
}

internal sealed class OfficialDocumentNotFoundException : Exception;
