using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;

namespace Jiaowu.Api.Modules.Theses.Application.Commands;

internal sealed class ArchiveCommands(AppDbContext context, ICurrentUserDataScope current,
    IConfiguration configuration, IWebHostEnvironment environment, ILogger logger)
    : ThesisCommand(context, current)
{
    public async Task<ThesisResult> SubmitFinal(Guid id, ThesisProposalCreate request, CancellationToken ct)
    {
        var project = await StudentProjects().Include(x => x.Student).Include(x => x.Batch).Include(x => x.Advisor).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision) return Stale();
        if (project.Student!.IsArchived || project.Student.Status != StudentStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalApprovedRequired"));
        if (!await CanArchive(project, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.FinalPublicationRequired"));
        var latest = await LatestFinal(id, ct);
        if (latest is not null && latest.Status != ThesisArchiveStatus.Returned)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.FinalAlreadyPendingOrLocked"));
        if (request.Files.Count != 1 || !await HasPdfHeader(request.Files[0], ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SingleFinalPdfRequired"));

        var submission = new ThesisFinalSubmission
        {
            ProjectId = id, Version = (latest?.Version ?? 0) + 1, StudentNote = request.Note?.Trim(),
            Status = project.Batch!.QualityManagementEnabled ? ThesisArchiveStatus.AdvisorPending : ThesisArchiveStatus.Pending
        };
        if (project.Batch.QualityManagementEnabled && !await EligibleAdvisors(project.Batch.CollegeId).AnyAsync(x => x.Id == project.AdvisorId && x.UserId != UserScope.UserId, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.AdvisorAccountUnavailable"));
        await using var attachments = new PreparedApprovalAttachments(configuration, environment, logger);
        var error = await attachments.PrepareAsync(db, FinalAttachmentType, submission.Id, UserScope.UserId,
            request.Files, ct, policyOverride: ManuscriptFilePolicy(FinalAttachmentType));
        if (error is not null) return Error(error);
        db.ThesisFinalSubmissions.Add(submission);
        if (project.Batch.QualityManagementEnabled && project.Advisor?.UserId is { } advisorUser)
            Notify(advisorUser, NotificationText.Resource("Notifications.Templates.GraduationTheses.FinalAdvisorPending"), project.Title!, id, "advisor");
        project.Revision = Guid.NewGuid();
        attachments.MarkSaveStarted();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || IsDuplicateKey(ex) || IsForeignKeyViolation(ex))
        {
            attachments.MarkSaveRolledBack();
            return Stale();
        }
        attachments.MarkSaved();
        return new Data(new { submission.Id });
    }

    public async Task<ThesisResult> ReviewFinal(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Student).Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision) return Stale();
        var submission = await LatestFinal(id, ct);
        if (submission?.Id != submissionId || submission.Status != ThesisArchiveStatus.Pending) return Stale();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ArchiveDecisionRequired"));
        if (request.Approved.Value && (!await CanArchive(project, ct) || !await db.ApprovalAttachments.AnyAsync(x =>
            x.ApprovalType == FinalAttachmentType && x.ApprovalId == submissionId, ct)))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ArchiveIneligible"));
        if (request.Approved.Value && project.Batch!.QualityManagementEnabled &&
            (await ArchiveChecklist(project, submission, ct)).Any(x => x.Required && !x.Complete))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.ArchiveChecklistIncomplete"));

        submission.Status = request.Approved.Value ? ThesisArchiveStatus.Locked : ThesisArchiveStatus.Returned;
        submission.ReviewNote = request.Note?.Trim();
        submission.ReviewedAt = DateTime.UtcNow;
        submission.ReviewedByUserId = UserScope.UserId;
        project.Revision = Guid.NewGuid();
        if (project.Student!.UserId is { } studentUser)
            Notify(studentUser, request.Approved.Value ? NotificationText.Resource("Notifications.Templates.GraduationTheses.FinalArchived") : NotificationText.Resource("Notifications.Templates.GraduationTheses.FinalReturned"), project.Title!, id, "student");
        return await Save(ct);
    }

    public async Task<ThesisResult> AdviseFinal(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await AdvisorProjects().Include(x => x.Advisor).Include(x => x.Student).Include(x => x.Batch)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Advisor!.IsArchived || project.Advisor.Status != TeacherStatus.Active || project.Student!.UserId == UserScope.UserId) return new Denied();
        if (!project.Batch!.QualityManagementEnabled || project.Revision != request.Revision) return Stale();
        var submission = await LatestFinal(id, ct);
        if (submission?.Id != submissionId || submission.Status != ThesisArchiveStatus.AdvisorPending) return Stale();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ArchiveDecisionRequired"));
        if (!await CanArchive(project, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ArchiveIneligible"));
        submission.AdvisorApproved = request.Approved; submission.AdvisorNote = request.Note?.Trim();
        submission.AdvisorReviewedAt = DateTime.UtcNow; submission.AdvisorReviewedByUserId = UserScope.UserId;
        submission.Status = request.Approved.Value ? ThesisArchiveStatus.Pending : ThesisArchiveStatus.Returned;
        project.Revision = Guid.NewGuid();
        if (project.Student.UserId is { } recipient)
            Notify(recipient, NotificationText.Resource("Notifications.Templates.GraduationTheses.FinalAdvisorUpdated"), project.Title!, id, "student");
        return await Save(ct);
    }
}
