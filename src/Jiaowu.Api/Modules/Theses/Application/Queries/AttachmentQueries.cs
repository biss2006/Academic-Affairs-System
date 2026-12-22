using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;

namespace Jiaowu.Api.Modules.Theses.Application.Queries;

internal sealed class AttachmentQueries(AppDbContext context, ICurrentUserDataScope current)
    : ThesisAccess(context, current)
{
    public async Task<ThesisResult> ProposalPolicy(CancellationToken ct)
    {
        var policy = await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == AttachmentType, ct)
            ?? ApprovalAttachmentPolicy.Default(AttachmentType);
        return new Data(new { policy.AllowedExtensions, policy.MaxFileBytes, policy.MaxFileCount });
    }

    public ThesisResult ManuscriptPolicy()
    {
        var policy = ManuscriptFilePolicy();
        return new Data(new { policy.AllowedExtensions, policy.MaxFileBytes, policy.MaxFileCount });
    }

    public ThesisResult FinalPolicy()
    {
        var policy = ManuscriptFilePolicy(FinalAttachmentType);
        return new Data(new { policy.AllowedExtensions, policy.MaxFileBytes, policy.MaxFileCount });
    }

    public async Task<ThesisResult> Download(Guid id, Guid submissionId, Guid attachmentId, CancellationToken ct)
    {
        if (!await AccessibleProjects().AnyAsync(x => x.Id == id && x.Submissions.Any(s => s.Id == submissionId), ct))
            return new Missing();
        return await DownloadThesisAttachment(AttachmentType, submissionId, attachmentId, ct);
    }

    public async Task<ThesisResult> DownloadFinal(Guid id, Guid submissionId, Guid attachmentId, CancellationToken ct)
    {
        if (!await AccessibleProjects().AnyAsync(x => x.Id == id, ct) ||
            !await db.ThesisFinalSubmissions.AnyAsync(x => x.Id == submissionId && x.ProjectId == id, ct))
            return new Missing();
        return await DownloadThesisAttachment(FinalAttachmentType, submissionId, attachmentId, ct);
    }

    public async Task<ThesisResult> DownloadManuscript(Guid id, Guid manuscriptId, Guid attachmentId, CancellationToken ct)
    {
        var primary = await AccessibleProjects().AnyAsync(x => x.Id == id, ct);
        var user = UserScope;
        var userId = user.UserId;
        var teacher = user.IsInRole(SystemRoles.Teacher);
        var canRead = await db.ThesisManuscripts.AnyAsync(x => x.Id == manuscriptId && x.ProjectId == id &&
            (primary || teacher && (x.Reviewer!.UserId == userId || x.Project!.DefenseRounds.Any(r => r.ManuscriptId == manuscriptId &&
                (r.Panel!.Chair!.UserId == userId || r.Panel.Members.Any(m => m.Teacher!.UserId == userId))))), ct);
        if (!canRead) return new Missing();
        return await DownloadThesisAttachment(ManuscriptAttachmentType, manuscriptId, attachmentId, ct);
    }

    private async Task<ThesisResult> DownloadThesisAttachment(string type, Guid submissionId, Guid attachmentId, CancellationToken ct)
    {
        var file = await db.ApprovalAttachments.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == attachmentId && x.ApprovalId == submissionId && x.ApprovalType == type, ct);
        if (file is null) return new Missing();
        return new Attachment(file);
    }
}
