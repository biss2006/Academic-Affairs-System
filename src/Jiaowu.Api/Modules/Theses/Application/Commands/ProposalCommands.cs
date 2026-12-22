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

internal sealed class ProposalCommands(AppDbContext context, ICurrentUserDataScope current,
    IConfiguration configuration, IWebHostEnvironment environment, ILogger logger)
    : ThesisCommand(context, current)
{
    public async Task<ThesisResult> Submit(Guid id, ThesisProposalCreate request, CancellationToken ct)
    {
        var project = await StudentProjects().Include(x => x.Batch).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision) return Stale();
        if (project.Student!.IsArchived || project.Student.Status != StudentStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalStudentIneligible"));
        if (project.ProposalStatus is not (ThesisProposalStatus.NotSubmitted or ThesisProposalStatus.Returned) ||
            project.AdvisorId is not { } advisorId || project.Title is null)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalStageInvalid"));
        if ((project.ProposalDeadlineOverride ?? project.Batch!.ProposalDeadline) < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlinePassed"));
        if (!await ProcessGate(id, ThesisProcessKind.TaskBook, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TaskBookRequired"));
        var advisorUserId = await EligibleAdvisors(project.Batch!.CollegeId).Where(x => x.Id == advisorId)
            .Select(x => x.UserId).SingleOrDefaultAsync(ct);
        if (advisorUserId is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.AdvisorAccountUnavailable"));
        if (advisorUserId == UserScope.UserId) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelfAdvisingNotAllowed"));
        if (request.Files.Count == 0) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalFilesRequired"));

        var version = await db.ThesisProposalSubmissions.Where(x => x.ProjectId == id)
            .MaxAsync(x => (int?)x.Version, ct) ?? 0;
        var submission = new ThesisProposalSubmission
        {
            ProjectId = id, Version = version + 1, Title = project.Title,
            AdvisorId = advisorId, Note = request.Note?.Trim()
        };
        await using var attachments = new PreparedApprovalAttachments(configuration, environment, logger);
        var attachmentError = await attachments.PrepareAsync(db, AttachmentType, submission.Id, UserScope.UserId, request.Files, ct);
        if (attachmentError is not null) return Error(attachmentError);

        project.ProposalStatus = ThesisProposalStatus.Pending;
        project.Revision = Guid.NewGuid();
        db.ThesisProposalSubmissions.Add(submission);
        attachments.MarkSaveStarted();
        try
        {
            await NotificationService.SendAsync(db, advisorUserId.Value, NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalPending"),
                NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalPendingDetail", project.Student.Name, submission.Title),
                $"/graduation-theses?tab=advisor&project={id}", ct, NotificationCategory.Approval);
        }
        catch (DbUpdateConcurrencyException)
        {
            attachments.MarkSaveRolledBack();
            return Stale();
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex) || IsForeignKeyViolation(ex))
        {
            attachments.MarkSaveRolledBack();
            return Stale();
        }
        attachments.MarkSaved();
        return new Data(new { submission.Id });
    }

    public async Task<ThesisResult> Review(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await AdvisorProjects().Include(x => x.Advisor).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Advisor!.IsArchived || project.Advisor.Status != TeacherStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.AdvisorCannotReviewProposal"));
        if (project.Student!.UserId == UserScope.UserId) return new Denied();
        if (project.Revision != request.Revision || project.ProposalStatus != ThesisProposalStatus.Pending)
            return Stale();
        var submission = await db.ThesisProposalSubmissions.SingleOrDefaultAsync(x => x.Id == submissionId &&
            x.ProjectId == id && x.Status == ThesisProposalStatus.Pending, ct);
        if (submission is null) return new Missing();
        if (request.Approved is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.ApproveOrReturnRequired"));
        if (request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalReturnCommentsRequired"));

        submission.Status = request.Approved.Value ? ThesisProposalStatus.Approved : ThesisProposalStatus.Returned;
        submission.ReviewNote = request.Note?.Trim();
        submission.ReviewedAt = DateTime.UtcNow;
        submission.ReviewedByUserId = UserScope.UserId;
        project.ProposalStatus = submission.Status;
        project.Revision = Guid.NewGuid();
        try
        {
            if (project.Student.UserId is { } userId)
                await NotificationService.SendAsync(db, userId,
                    request.Approved.Value ? NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalApproved") : NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalReturned"),
                    NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalReviewUpdated", submission.Title),
                    $"/graduation-theses?tab=student&project={id}", ct, NotificationCategory.Approval);
            else
                await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        return new Saved();
    }
}
