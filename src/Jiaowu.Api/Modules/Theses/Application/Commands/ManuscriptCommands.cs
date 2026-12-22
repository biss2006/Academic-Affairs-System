using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;
using static Jiaowu.Api.Modules.Theses.Domain.ThesisRules;

namespace Jiaowu.Api.Modules.Theses.Application.Commands;

internal sealed class ManuscriptCommands(AppDbContext context, ICurrentUserDataScope current,
    IConfiguration configuration, IWebHostEnvironment environment, ILogger logger)
    : ThesisCommand(context, current)
{
    public async Task<ThesisResult> SubmitManuscript(Guid id, ThesisProposalCreate request, CancellationToken ct)
    {
        var project = await StudentProjects().Include(x => x.Student).Include(x => x.Batch)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision) return Stale();
        if (project.ProposalStatus != ThesisProposalStatus.Approved ||
            project.Student!.IsArchived || project.Student.Status != StudentStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalApprovedRequired"));
        var revision = project.Progress == ThesisProgress.RevisionRequired;
        if (!revision && project.Progress is not (ThesisProgress.AwaitingManuscript or ThesisProgress.AdvisorReturned or ThesisProgress.ReviewerReturned))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ManuscriptStageInvalid"));
        if (!await ProcessGate(id, ThesisProcessKind.Midterm, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.MidtermRequired"));
        if (!revision && (project.ManuscriptDeadlineOverride ?? project.Batch!.ManuscriptDeadline) < SchoolToday)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ManuscriptDeadlinePassed"));
        if (request.Files.Count != 1) return Error(SharedResourceText.Get("GraduationTheses.Messages.SingleManuscriptPdfRequired"));
        var advisorUser = await EligibleAdvisors(project.Batch!.CollegeId).Where(x => x.Id == project.AdvisorId)
            .Select(x => x.UserId).SingleOrDefaultAsync(ct);
        if (advisorUser is null || advisorUser == UserScope.UserId) return Error(SharedResourceText.Get("GraduationTheses.Messages.AdvisorAccountUnavailable"));

        if (!await HasPdfHeader(request.Files[0], ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.InvalidManuscriptPdf"));

        var version = await db.ThesisManuscripts.Where(x => x.ProjectId == id).MaxAsync(x => (int?)x.Version, ct) ?? 0;
        var manuscript = new ThesisManuscript
        {
            ProjectId = id, Version = version + 1, IsDefenseRevision = revision, StudentNote = request.Note?.Trim()
        };
        await using var attachments = new PreparedApprovalAttachments(configuration, environment, logger);
        var error = await attachments.PrepareAsync(db, ManuscriptAttachmentType, manuscript.Id, UserScope.UserId,
            request.Files, ct, policyOverride: ManuscriptFilePolicy());
        if (error is not null) return Error(error);
        db.ThesisManuscripts.Add(manuscript);
        Transition(project, revision ? ThesisProgress.RevisionReview : ThesisProgress.AdvisorReview);
        Notify(advisorUser.Value, NotificationText.Resource("Notifications.Templates.GraduationTheses.ManuscriptPending"), project.Title!, id, "advisor");
        attachments.MarkSaveStarted();
        try
        {
            await db.SaveChangesAsync(ct);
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
        return new Data(new { manuscript.Id });
    }

    public async Task<ThesisResult> AdviseManuscript(Guid id, Guid manuscriptId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await AdvisorProjects().Include(x => x.Student).Include(x => x.Advisor).Include(x => x.Batch)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Student!.UserId == UserScope.UserId || project.Advisor!.IsArchived || project.Advisor.Status != TeacherStatus.Active)
            return new Denied();
        if (project.Revision != request.Revision || project.Progress is not (ThesisProgress.AdvisorReview or ThesisProgress.RevisionReview))
            return Stale();
        var manuscript = await LatestManuscript(id, ct);
        if (manuscript?.Id != manuscriptId) return Stale();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ReviewDecisionRequired"));

        if (project.Batch!.QualityManagementEnabled && !manuscript.IsDefenseRevision && request.Approved.Value && !ValidThesisScore(request.Score))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.ReviewScoreRequired"));
        manuscript.AdvisorApproved = request.Approved;
        manuscript.AdvisorScore = request.Approved.Value ? request.Score : null;
        manuscript.AdvisorNote = request.Note?.Trim();
        manuscript.AdvisorReviewedAt = DateTime.UtcNow;
        manuscript.AdvisorReviewedByUserId = UserScope.UserId;
        var next = manuscript.IsDefenseRevision
            ? request.Approved.Value ? ThesisProgress.ReadyToPublish : ThesisProgress.RevisionRequired
            : request.Approved.Value ? ThesisProgress.AwaitingReviewer : ThesisProgress.AdvisorReturned;
        Transition(project, next);
        if (project.Student.UserId is { } studentUser)
            Notify(studentUser, request.Approved.Value ? NotificationText.Resource("Notifications.Templates.GraduationTheses.AdvisorApproved") : NotificationText.Resource("Notifications.Templates.GraduationTheses.AdvisorReturned"), project.Title!, id, "student");
        return await Save(ct);
    }

    public async Task<ThesisResult> AssignReviewer(Guid id, Guid manuscriptId, ThesisReviewerAssignment request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).Include(x => x.Student).Include(x => x.Advisor)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision || project.Progress is not (ThesisProgress.AwaitingReviewer or ThesisProgress.ReviewerReview))
            return Stale();
        var manuscript = await LatestManuscript(id, ct);
        if (manuscript?.Id != manuscriptId) return Stale();
        var reviewerUser = await EligibleAdvisors(project.Batch!.CollegeId)
            .Where(x => x.Id == request.ReviewerId && x.Id != project.AdvisorId && x.UserId != project.Student!.UserId &&
                x.UserId != project.Advisor!.UserId)
            .Select(x => x.UserId).SingleOrDefaultAsync(ct);
        if (reviewerUser is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.ReviewerRequired"));
        if (manuscript.ReviewerId == request.ReviewerId) return new Saved();

        manuscript.ReviewerId = request.ReviewerId;
        Transition(project, ThesisProgress.ReviewerReview);
        Notify(reviewerUser.Value, NotificationText.Resource("Notifications.Templates.GraduationTheses.ReviewerPending"), project.Title!, id, "review");
        return await Save(ct);
    }

    public async Task<ThesisResult> ReviewManuscript(Guid id, Guid manuscriptId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await ReviewProjects().Include(x => x.Student).Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision || project.Progress != ThesisProgress.ReviewerReview) return Stale();
        var manuscript = await LatestManuscript(id, ct);
        if (manuscript?.Id != manuscriptId || !await db.Teachers.AnyAsync(x =>
            x.Id == manuscript.ReviewerId && x.UserId == UserScope.UserId && x.Status == TeacherStatus.Active && !x.IsArchived, ct))
            return new Denied();
        if (request.Approved is null || string.IsNullOrWhiteSpace(request.Note))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.DefenseAdmissionReviewRequired"));

        if (project.Batch!.QualityManagementEnabled && request.Approved.Value && !ValidThesisScore(request.Score))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.ReviewScoreRequired"));
        manuscript.AdmittedToDefense = request.Approved;
        manuscript.ReviewerScore = request.Approved.Value ? request.Score : null;
        manuscript.ReviewerNote = request.Note.Trim();
        manuscript.ReviewedAt = DateTime.UtcNow;
        manuscript.ReviewedByUserId = UserScope.UserId;
        Transition(project, request.Approved.Value ? ThesisProgress.ReadyForDefense : ThesisProgress.ReviewerReturned);
        if (project.Student!.UserId is { } studentUser)
            Notify(studentUser, request.Approved.Value ? NotificationText.Resource("Notifications.Templates.GraduationTheses.ReviewerApproved") : NotificationText.Resource("Notifications.Templates.GraduationTheses.ReviewerReturned"), project.Title!, id, "student");
        return await Save(ct);
    }

    public async Task<ThesisResult> ReviewDefenseEligibility(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).Include(x => x.Student).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision || project.Progress != ThesisProgress.ReadyForDefense) return Stale();
        if (!project.Batch!.QualityManagementEnabled || request.Approved is null || string.IsNullOrWhiteSpace(request.Note))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.EligibilityOpinionRequired"));
        var manuscript = await LatestManuscript(id, ct);
        if (manuscript?.AdvisorApproved != true || manuscript.AdmittedToDefense != true ||
            !await ProcessGate(id, ThesisProcessKind.Midterm, ct) || project.Student!.IsArchived || project.Student.Status != StudentStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Quality.EligibilityNotReady"));
        project.EligibleManuscriptId = request.Approved.Value ? manuscript.Id : null;
        project.EligibilityNote = request.Note.Trim();
        project.EligibilityReviewedAt = DateTime.UtcNow; project.EligibilityReviewedByUserId = UserScope.UserId;
        project.Revision = Guid.NewGuid();
        if (project.Student.UserId is { } recipient)
            Notify(recipient, NotificationText.Resource("Notifications.Templates.GraduationTheses.EligibilityUpdated"), project.Title!, id, "student");
        return await Save(ct);
    }
}
