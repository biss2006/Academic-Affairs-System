using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Net.Mime;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Attachments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    private const string ManuscriptAttachmentType = "ThesisManuscript";

    [HttpGet("review-tasks")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> ReviewTasks([FromQuery] string? keyword, [FromQuery] int page = 1, CancellationToken ct = default,
        [FromQuery] ThesisProgress? progress = null) =>
        ListProjects(ReviewProjects(pendingOnly: progress == ThesisProgress.ReviewerReview), keyword, null, page, ct, progress);

    [HttpGet("defense-tasks")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> DefenseTasks([FromQuery] string? keyword, [FromQuery] int page = 1, CancellationToken ct = default,
        [FromQuery] ThesisProgress? progress = null) =>
        ListProjects(DefenseProjects(pendingOnly: progress == ThesisProgress.DefenseScheduled), keyword, null, page, ct, progress);

    [HttpGet("projects/{id:guid}/workflow")]
    public async Task<IActionResult> Workflow(Guid id, CancellationToken ct)
    {
        var primary = await AccessibleProjects().AnyAsync(x => x.Id == id, ct);
        var reviewer = await ReviewProjects().AnyAsync(x => x.Id == id, ct);
        var panelMember = await DefenseProjects().AnyAsync(x => x.Id == id, ct);
        if (!primary && !reviewer && !panelMember) return NotFound();

        var project = await db.GraduationThesisProjects.AsNoTracking().Where(x => x.Id == id).Select(x => new
        {
            x.Id, x.BatchId, x.Title, x.Revision, x.Progress, x.ProposalStatus, x.ResultPublishedAt,
            x.EligibleManuscriptId, x.EligibilityNote, x.EligibilityReviewedAt,
            x.Batch!.QualityManagementEnabled, x.Batch.AdvisorWeight, x.Batch.ReviewerWeight, x.Batch.DefenseWeight,
            x.Batch!.IsOpen, ManuscriptDeadline = x.ManuscriptDeadlineOverride ?? x.Batch.ManuscriptDeadline, StudentName = x.Student!.Name,
            StudentActive = !x.Student.IsArchived && x.Student.Status == StudentStatus.Active,
            StudentUser = x.Student.UserId, AdvisorUser = x.Advisor != null ? x.Advisor.UserId : null,
            AdvisorActive = x.Advisor != null && !x.Advisor.IsArchived && x.Advisor.Status == TeacherStatus.Active
        }).SingleAsync(ct);
        var self = UserScope.IsInRole(SystemRoles.Student) && project.StudentUser == UserScope.UserId;
        var advisor = UserScope.IsInRole(SystemRoles.Teacher) && project.AdvisorActive && project.AdvisorUser == UserScope.UserId;
        var manages = ManagesTheses && await ManagedBatches().AnyAsync(x => x.Id == project.BatchId, ct);
        var userId = UserScope.UserId;
        var canSeeInternal = manages || advisor;
        var currentManuscriptId = await db.ThesisManuscripts.Where(x => x.ProjectId == id)
            .OrderByDescending(x => x.Version).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        var manuscripts = await db.ThesisManuscripts.AsNoTracking().Where(x => x.ProjectId == id &&
            (primary || reviewer && x.Reviewer!.UserId == userId ||
                panelMember && x.Project!.DefenseRounds.Any(r => r.ManuscriptId == x.Id &&
                    (r.Panel!.Chair!.UserId == userId || r.Panel.Members.Any(m => m.Teacher!.UserId == userId)))))
            .OrderByDescending(x => x.Version).Select(x => new
            {
                x.Id, x.Version, x.IsDefenseRevision, x.CreatedAt, x.StudentNote,
                x.AdvisorApproved, x.AdvisorNote, x.ReviewerId, x.AdvisorScore, x.ReviewerScore,
                ReviewerName = x.Reviewer != null ? x.Reviewer.Name : null,
                x.AdmittedToDefense, x.ReviewerNote,
                IsReviewer = x.Reviewer != null && x.Reviewer.UserId == userId &&
                    !x.Reviewer.IsArchived && x.Reviewer.Status == TeacherStatus.Active
            }).ToListAsync(ct);
        var manuscriptIds = manuscripts.Select(x => x.Id).ToArray();
        var files = await db.ApprovalAttachments.AsNoTracking().Where(x =>
                x.ApprovalType == ManuscriptAttachmentType && manuscriptIds.Contains(x.ApprovalId))
            .OrderBy(x => x.CreatedAt).Select(x => new { x.ApprovalId, x.Id, x.FileName, x.Length }).ToListAsync(ct);
        var rounds = await db.ThesisDefenseRounds.AsNoTracking().Where(x => x.ProjectId == id &&
            (manages || advisor || self || panelMember &&
                (x.Panel!.Chair!.UserId == userId || x.Panel.Members.Any(m => m.Teacher!.UserId == userId))))
            .OrderByDescending(x => x.Round).Select(x => new
            {
                x.Id, x.Round, x.ManuscriptId, x.PanelId, PanelName = x.Panel!.Name, x.Panel.StartsAt, x.Panel.Location,
                x.Decision, x.Score, x.Note, x.AdvisorScore, x.ReviewerScore, x.DefenseScore, x.AdvisorWeight, x.ReviewerWeight, x.DefenseWeight,
                IsChair = x.Panel.Chair!.UserId == userId && !x.Panel.Chair.IsArchived && x.Panel.Chair.Status == TeacherStatus.Active,
                IsMember = x.Panel.Chair.UserId == userId || x.Panel.Members.Any(m => m.Teacher!.UserId == userId)
            }).ToListAsync(ct);
        var latest = manuscripts.FirstOrDefault();
        var lastRound = rounds.FirstOrDefault();
        var eligible = project.IsOpen && project.ProposalStatus == ThesisProposalStatus.Approved;
        var pastDeadline = project.ManuscriptDeadline < SchoolToday;
        var midtermReady = await ProcessGate(id, ThesisProcessKind.Midterm, ct);
        return Ok(new
        {
            project.Id, project.BatchId, project.Title, project.StudentName, project.Revision, project.Progress,
            project.ProposalStatus, project.ResultPublishedAt, project.ManuscriptDeadline,
            MidtermReady = midtermReady,
            project.QualityManagementEnabled, project.AdvisorWeight, project.ReviewerWeight, project.DefenseWeight,
            EligibilityApproved = !project.QualityManagementEnabled || project.EligibleManuscriptId == currentManuscriptId && currentManuscriptId.HasValue,
            project.EligibilityNote, project.EligibilityReviewedAt,
            CanReviewEligibility = manages && project.QualityManagementEnabled && project.Progress == ThesisProgress.ReadyForDefense,
            RequiresReviewScore = project.QualityManagementEnabled && project.Progress is ThesisProgress.AdvisorReview or ThesisProgress.ReviewerReview,
            CanSubmit = self && eligible && project.StudentActive && midtermReady &&
                (project.Progress == ThesisProgress.RevisionRequired || !pastDeadline && project.Progress is
                    ThesisProgress.AwaitingManuscript or ThesisProgress.AdvisorReturned or ThesisProgress.ReviewerReturned),
            CanAdvise = advisor && project.Progress is ThesisProgress.AdvisorReview or ThesisProgress.RevisionReview,
            CanAssignReviewer = manages && project.Progress is ThesisProgress.AwaitingReviewer or ThesisProgress.ReviewerReview,
            CanReview = reviewer && latest?.IsReviewer == true && latest.Id == currentManuscriptId && project.Progress == ThesisProgress.ReviewerReview,
            CanSchedule = manages && project.Progress is ThesisProgress.ReadyForDefense or ThesisProgress.RedefenseRequired or ThesisProgress.DefenseScheduled,
            CanRecordDefense = panelMember && lastRound?.IsChair == true && project.Progress == ThesisProgress.DefenseScheduled,
            CanPublish = manages && project.Progress == ThesisProgress.ReadyToPublish,
            CanViewArchive = primary,
            Result = lastRound is not null && (project.ResultPublishedAt.HasValue || manages && project.Progress == ThesisProgress.ReadyToPublish)
                ? new { Decision = FinalDecision(lastRound.Decision), lastRound.Score, lastRound.Note, lastRound.AdvisorScore, lastRound.ReviewerScore, lastRound.DefenseScore,
                    lastRound.AdvisorWeight, lastRound.ReviewerWeight, lastRound.DefenseWeight } : null,
            Manuscripts = manuscripts.Select(m => new
            {
                m.Id, m.Version, m.IsDefenseRevision, m.CreatedAt, m.StudentNote, m.AdvisorApproved, m.AdvisorNote,
                ReviewerId = manages ? m.ReviewerId : null,
                ReviewerName = manages || advisor || m.IsReviewer ? m.ReviewerName : null,
                m.AdmittedToDefense, m.ReviewerNote,
                AdvisorScore = canSeeInternal || project.ResultPublishedAt.HasValue ? m.AdvisorScore : null,
                ReviewerScore = canSeeInternal || m.IsReviewer || project.ResultPublishedAt.HasValue ? m.ReviewerScore : null,
                Files = files.Where(f => f.ApprovalId == m.Id).Select(f => new { f.Id, f.FileName, f.Length })
            }),
            Rounds = rounds.Select(r => new
            {
                r.Id, r.Round, r.ManuscriptId, r.PanelId, r.PanelName, r.StartsAt, r.Location,
                AdvisorScore = canSeeInternal || panelMember && r.IsMember || project.ResultPublishedAt.HasValue ? r.AdvisorScore : null,
                ReviewerScore = canSeeInternal || panelMember && r.IsMember || project.ResultPublishedAt.HasValue ? r.ReviewerScore : null,
                DefenseScore = canSeeInternal || panelMember && r.IsMember || project.ResultPublishedAt.HasValue ? r.DefenseScore : null,
                r.AdvisorWeight, r.ReviewerWeight, r.DefenseWeight,
                Decision = canSeeInternal || panelMember && r.IsMember || project.ResultPublishedAt.HasValue ||
                    r.Decision is ThesisDefenseDecision.Revise or ThesisDefenseDecision.Redefend ? r.Decision : null,
                Score = canSeeInternal || panelMember && r.IsMember || project.ResultPublishedAt.HasValue ? r.Score : null,
                Note = canSeeInternal || panelMember && r.IsMember || project.ResultPublishedAt.HasValue ||
                    r.Decision is ThesisDefenseDecision.Revise or ThesisDefenseDecision.Redefend ? r.Note : null
            })
        });
    }

    [HttpGet("manuscript-policy")]
    [Authorize(Roles = SystemRoles.Student)]
    public IActionResult ManuscriptPolicy()
    {
        var policy = ManuscriptFilePolicy();
        return Ok(new { policy.AllowedExtensions, policy.MaxFileBytes, policy.MaxFileCount });
    }

    [HttpPost("projects/{id:guid}/manuscripts")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public async Task<IActionResult> SubmitManuscript(Guid id, [FromForm] ThesisProposalCreate request, CancellationToken ct)
    {
        var project = await StudentProjects().Include(x => x.Student).Include(x => x.Batch)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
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
        return Ok(new { manuscript.Id });
    }

    [HttpPost("projects/{id:guid}/manuscripts/{manuscriptId:guid}/advisor-review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> AdviseManuscript(Guid id, Guid manuscriptId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await AdvisorProjects().Include(x => x.Student).Include(x => x.Advisor).Include(x => x.Batch)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Student!.UserId == UserScope.UserId || project.Advisor!.IsArchived || project.Advisor.Status != TeacherStatus.Active)
            return Forbid();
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

    [HttpPut("projects/{id:guid}/manuscripts/{manuscriptId:guid}/reviewer")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> AssignReviewer(Guid id, Guid manuscriptId, ThesisReviewerAssignment request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).Include(x => x.Student).Include(x => x.Advisor)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision || project.Progress is not (ThesisProgress.AwaitingReviewer or ThesisProgress.ReviewerReview))
            return Stale();
        var manuscript = await LatestManuscript(id, ct);
        if (manuscript?.Id != manuscriptId) return Stale();
        var reviewerUser = await EligibleAdvisors(project.Batch!.CollegeId)
            .Where(x => x.Id == request.ReviewerId && x.Id != project.AdvisorId && x.UserId != project.Student!.UserId &&
                x.UserId != project.Advisor!.UserId)
            .Select(x => x.UserId).SingleOrDefaultAsync(ct);
        if (reviewerUser is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.ReviewerRequired"));
        if (manuscript.ReviewerId == request.ReviewerId) return NoContent();

        manuscript.ReviewerId = request.ReviewerId;
        Transition(project, ThesisProgress.ReviewerReview);
        Notify(reviewerUser.Value, NotificationText.Resource("Notifications.Templates.GraduationTheses.ReviewerPending"), project.Title!, id, "review");
        return await Save(ct);
    }

    [HttpPost("projects/{id:guid}/manuscripts/{manuscriptId:guid}/review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> ReviewManuscript(Guid id, Guid manuscriptId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await ReviewProjects().Include(x => x.Student).Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision || project.Progress != ThesisProgress.ReviewerReview) return Stale();
        var manuscript = await LatestManuscript(id, ct);
        if (manuscript?.Id != manuscriptId || !await db.Teachers.AnyAsync(x =>
            x.Id == manuscript.ReviewerId && x.UserId == UserScope.UserId && x.Status == TeacherStatus.Active && !x.IsArchived, ct))
            return Forbid();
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

    [HttpGet("projects/{id:guid}/manuscripts/{manuscriptId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadManuscript(Guid id, Guid manuscriptId, Guid attachmentId, CancellationToken ct)
    {
        var primary = await AccessibleProjects().AnyAsync(x => x.Id == id, ct);
        var user = UserScope;
        var userId = user.UserId;
        var teacher = user.IsInRole(SystemRoles.Teacher);
        var canRead = await db.ThesisManuscripts.AnyAsync(x => x.Id == manuscriptId && x.ProjectId == id &&
            (primary || teacher && (x.Reviewer!.UserId == userId || x.Project!.DefenseRounds.Any(r => r.ManuscriptId == manuscriptId &&
                (r.Panel!.Chair!.UserId == userId || r.Panel.Members.Any(m => m.Teacher!.UserId == userId))))), ct);
        if (!canRead) return NotFound();
        return await DownloadThesisAttachment(ManuscriptAttachmentType, manuscriptId, attachmentId, ct);
    }

    private async Task<IActionResult> DownloadThesisAttachment(string type, Guid submissionId, Guid attachmentId, CancellationToken ct)
    {
        var file = await db.ApprovalAttachments.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == attachmentId && x.ApprovalId == submissionId && x.ApprovalType == type, ct);
        if (file is null) return NotFound();
        Response.ContentType = MediaTypeNames.Application.Octet;
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.ContentLength = file.Length;
        await new ApprovalAttachmentStorage(configuration, environment).CopyToAsync(file.StorageProvider, file.StorageKey, Response.Body, ct);
        return new EmptyResult();
    }

    [HttpGet("batches/{id:guid}/defense-panels")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> DefensePanels(Guid id, CancellationToken ct)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return NotFound();
        return Ok(await db.ThesisDefensePanels.AsNoTracking().Where(x => x.BatchId == id)
            .OrderBy(x => x.StartsAt).ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id, x.Revision, x.Name, x.StartsAt, x.Location, x.ChairId, ChairName = x.Chair!.Name,
                AssignedCount = x.Rounds.Count,
                CanEdit = !x.Rounds.Any(r => r.Decision != null),
                Members = x.Members.Select(m => new { Id = m.TeacherId, m.Teacher!.Name }).ToList()
            }).ToListAsync(ct));
    }

    [HttpPost("batches/{id:guid}/defense-panels")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> CreateDefensePanel(Guid id, ThesisDefensePanelRequest request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (!batch.IsOpen) return Error(SharedResourceText.Get("GraduationTheses.Messages.OpenBatchRequired"));
        if (!await ValidPanelMembers(batch.CollegeId, request, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelMembersRequired"));
        var panel = new ThesisDefensePanel
        {
            BatchId = id, Name = request.Name.Trim(), StartsAt = request.StartsAt.UtcDateTime,
            Location = request.Location.Trim(), ChairId = request.ChairId,
            Members = request.MemberIds.Distinct().Select(x => new ThesisDefensePanelMember { TeacherId = x }).ToList()
        };
        db.ThesisDefensePanels.Add(panel);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return Conflict(new { message = SharedResourceText.Get("GraduationTheses.Workflow.Messages.DefenseGroupExists") });
        }
        return Ok(new { panel.Id });
    }

    [HttpPut("batches/{id:guid}/defense-panels/{panelId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> EditDefensePanel(Guid id, Guid panelId, ThesisDefensePanelRequest request, CancellationToken ct)
    {
        var college = await ManagedBatches().Where(x => x.Id == id).Select(x => (Guid?)x.CollegeId).SingleOrDefaultAsync(ct);
        if (college is null) return NotFound();
        var panel = await db.ThesisDefensePanels.Include(x => x.Members).SingleOrDefaultAsync(x => x.Id == panelId && x.BatchId == id, ct);
        if (panel is null) return NotFound();
        if (panel.Revision != request.Revision) return Stale();
        if (await db.ThesisDefenseRounds.AnyAsync(x => x.PanelId == panel.Id && x.Decision != null, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelResultsPreventEdit"));
        if (!await ValidPanelMembers(college.Value, request, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelMembersRequired"));
        var memberIds = request.MemberIds.Distinct().ToHashSet();
        var panelTeachers = memberIds.Append(request.ChairId).Distinct().ToArray();
        var studentUsers = db.ThesisDefenseRounds.Where(x => x.PanelId == panel.Id).Select(x => x.Project!.Student!.UserId);
        if (await db.Teachers.AnyAsync(x => panelTeachers.Contains(x.Id) && x.UserId != null && studentUsers.Contains(x.UserId), ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.StudentCannotJoinOwnPanel"));
        var existing = panel.Members.Select(x => x.TeacherId).ToHashSet();
        foreach (var member in panel.Members.Where(x => !memberIds.Contains(x.TeacherId)).ToArray())
            panel.Members.Remove(member);
        foreach (var member in memberIds.Except(existing))
            panel.Members.Add(new ThesisDefensePanelMember { TeacherId = member });
        panel.Name = request.Name.Trim();
        panel.StartsAt = request.StartsAt.UtcDateTime;
        panel.Location = request.Location.Trim();
        panel.ChairId = request.ChairId;
        panel.Revision = Guid.NewGuid();
        var affected = await db.ThesisDefenseRounds.Where(x => x.PanelId == panel.Id)
            .Select(x => new { x.ProjectId, x.Project!.Title, x.Project.Student!.UserId }).ToListAsync(ct);
        var chairUser = await db.Teachers.Where(x => x.Id == panel.ChairId).Select(x => x.UserId).SingleAsync(ct);
        foreach (var item in affected)
        {
            if (item.UserId is { } studentUser)
                Notify(studentUser, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRescheduled"), item.Title!, item.ProjectId, "student");
            if (chairUser.HasValue)
                Notify(chairUser.Value, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRescheduled"), item.Title!, item.ProjectId, "defense");
        }
        try
        {
            return await Save(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return Conflict(new { message = SharedResourceText.Get("GraduationTheses.Workflow.Messages.DefenseGroupExists") });
        }
    }

    [HttpPost("projects/{id:guid}/defense-rounds")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> ScheduleDefense(Guid id, ThesisDefenseSchedule request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Student).Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision || project.Progress is not (ThesisProgress.ReadyForDefense or ThesisProgress.RedefenseRequired or ThesisProgress.DefenseScheduled))
            return Stale();
        var currentManuscript = await LatestManuscript(id, ct);
        if (project.Batch!.QualityManagementEnabled && (currentManuscript is null || project.EligibleManuscriptId != currentManuscript.Id ||
            !ValidThesisScore(currentManuscript.AdvisorScore) || !ValidThesisScore(currentManuscript.ReviewerScore)))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.EligibilityRequired"));
        var panel = await db.ThesisDefensePanels.Include(x => x.Chair).SingleOrDefaultAsync(x => x.Id == request.PanelId && x.BatchId == project.BatchId, ct);
        if (panel is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelRequired"));
        if (panel.Chair!.IsArchived || panel.Chair.Status != TeacherStatus.Active || panel.Chair.UserId is null)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.DefenseChairUnavailable"));
        if (project.Student!.UserId is { } studentAccount &&
            (panel.Chair.UserId == studentAccount || await db.Set<ThesisDefensePanelMember>()
                .AnyAsync(x => x.PanelId == panel.Id && x.Teacher!.UserId == studentAccount, ct)))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.StudentCannotJoinOwnPanel"));

        var last = await db.ThesisDefenseRounds.Where(x => x.ProjectId == id).OrderByDescending(x => x.Round).FirstOrDefaultAsync(ct);
        if (project.Progress == ThesisProgress.DefenseScheduled)
        {
            if (last is null || last.Decision.HasValue) return Stale();
            if (last.PanelId == panel.Id) return NoContent();
            last.PanelId = panel.Id;
        }
        else
        {
            var manuscript = await LatestManuscript(id, ct);
            if (manuscript?.AdmittedToDefense != true) return Error(SharedResourceText.Get("GraduationTheses.Messages.ReviewedManuscriptRequired"));
            db.ThesisDefenseRounds.Add(new ThesisDefenseRound
            {
                ProjectId = id, PanelId = panel.Id, ManuscriptId = manuscript.Id, Round = (last?.Round ?? 0) + 1,
                AdvisorScore = project.Batch.QualityManagementEnabled ? manuscript.AdvisorScore : null,
                ReviewerScore = project.Batch.QualityManagementEnabled ? manuscript.ReviewerScore : null,
                AdvisorWeight = project.Batch.QualityManagementEnabled ? project.Batch.AdvisorWeight : 0,
                ReviewerWeight = project.Batch.QualityManagementEnabled ? project.Batch.ReviewerWeight : 0,
                DefenseWeight = project.Batch.QualityManagementEnabled ? project.Batch.DefenseWeight : 0
            });
        }
        panel.Revision = Guid.NewGuid();
        Transition(project, ThesisProgress.DefenseScheduled);
        if (project.Student.UserId is { } studentUser)
            Notify(studentUser, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseScheduled", panel.Name), project.Title!, id, "student");
        if (panel.Chair.UserId is { } chairUser)
            Notify(chairUser, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefensePending"), project.Title!, id, "defense");
        try
        {
            return await Save(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return Stale();
        }
    }

    [HttpPost("projects/{id:guid}/defense-rounds/{roundId:guid}/decision")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> RecordDefense(Guid id, Guid roundId, ThesisDefenseResult request, CancellationToken ct)
    {
        var round = await db.ThesisDefenseRounds.Include(x => x.Panel).ThenInclude(x => x!.Chair)
            .Include(x => x.Project).ThenInclude(x => x!.Student).SingleOrDefaultAsync(x =>
                x.Id == roundId && x.ProjectId == id && x.Panel!.Chair!.UserId == UserScope.UserId &&
                x.Panel.Chair.Status == TeacherStatus.Active && !x.Panel.Chair.IsArchived, ct);
        if (round is null) return NotFound();
        var project = round.Project!;
        if (project.Student!.UserId == UserScope.UserId) return Forbid();
        if (project.Revision != request.Revision || project.Progress != ThesisProgress.DefenseScheduled || round.Decision.HasValue)
            return Stale();
        if (!Enum.IsDefined(request.Decision) || request.Score is not (>= 0 and <= 100) || decimal.Round(request.Score.Value, 2) != request.Score ||
            (request.Decision != ThesisDefenseDecision.Passed && string.IsNullOrWhiteSpace(request.Note)))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.DefenseResultInvalid"));

        round.Decision = request.Decision;
        round.DefenseScore = request.Score;
        var weighted = round.AdvisorScore.HasValue && round.ReviewerScore.HasValue;
        if (weighted && !ValidWeights(round.AdvisorWeight, round.ReviewerWeight, round.DefenseWeight))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.InvalidWeights"));
        round.Score = weighted ? decimal.Round((round.AdvisorScore!.Value * round.AdvisorWeight + round.ReviewerScore!.Value * round.ReviewerWeight + request.Score!.Value * round.DefenseWeight) / 100m, 2, MidpointRounding.AwayFromZero) : request.Score;
        round.Note = request.Note?.Trim();
        round.DecidedAt = DateTime.UtcNow;
        round.DecidedByUserId = UserScope.UserId;
        round.Panel!.Revision = Guid.NewGuid();
        var next = request.Decision switch
        {
            ThesisDefenseDecision.Revise => ThesisProgress.RevisionRequired,
            ThesisDefenseDecision.Redefend => ThesisProgress.RedefenseRequired,
            _ => ThesisProgress.ReadyToPublish
        };
        Transition(project, next);
        if (project.Student.UserId is { } studentUser && next != ThesisProgress.ReadyToPublish)
            Notify(studentUser, next == ThesisProgress.RevisionRequired ? NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRevisionRequired") : NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRepeatRequired"),
                project.Title!, id, "student");
        return await Save(ct);
    }

    [HttpGet("batches/{id:guid}/results")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> BatchResults(Guid id, [FromQuery] int page = 1, CancellationToken ct = default)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return NotFound();
        const int pageSize = 50;
        var projects = db.GraduationThesisProjects.AsNoTracking().Where(x => x.BatchId == id &&
            (x.Progress == ThesisProgress.ReadyToPublish || x.Progress == ThesisProgress.Published));
        var total = await projects.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
        var items = await projects.OrderBy(x => x.ResultPublishedAt != null).ThenBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id, x.Revision, x.Title, x.Student!.StudentNumber, StudentName = x.Student.Name, x.Progress, x.ResultPublishedAt,
                Result = x.DefenseRounds.OrderByDescending(r => r.Round).Select(r => new
                {
                    Decision = r.Decision == ThesisDefenseDecision.Revise ? ThesisDefenseDecision.Passed : r.Decision,
                    r.Score, r.Note, r.AdvisorScore, r.ReviewerScore, r.DefenseScore, r.AdvisorWeight, r.ReviewerWeight, r.DefenseWeight
                }).FirstOrDefault()
            }).ToListAsync(ct);
        return Ok(new { items, total, page, pageSize });
    }

    [HttpPost("batches/{id:guid}/publish-results")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> PublishResults(Guid id, ThesisPublishRequest request, CancellationToken ct)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return NotFound();
        var ids = request.Results.Select(x => x.Id).Distinct().ToArray();
        if (ids.Length != request.Results.Length) return Error(SharedResourceText.Get("GraduationTheses.Messages.DuplicatePublicationStudents"));
        var results = await db.GraduationThesisProjects.Include(x => x.Student)
            .Where(x => x.BatchId == id && ids.Contains(x.Id)).ToListAsync(ct);
        var revisions = request.Results.ToDictionary(x => x.Id, x => x.Revision);
        if (results.Count != ids.Length || results.Any(x => x.Progress != ThesisProgress.ReadyToPublish || x.Revision != revisions[x.Id]))
            return Stale();

        var now = DateTime.UtcNow;
        foreach (var result in results)
        {
            Transition(result, ThesisProgress.Published);
            result.ResultPublishedAt = now;
            result.ResultPublishedByUserId = UserScope.UserId;
            if (result.Student!.UserId is { } student)
                Notify(student, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseResultsPublished"), result.Title!, result.Id, "student");
        }
        return await Save(ct);
    }

    private IQueryable<GraduationThesisProject> ReviewProjects(bool pendingOnly = false)
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen &&
            UserScope.IsInRole(SystemRoles.Teacher) && x.Manuscripts.Any(m => m.Reviewer!.UserId == userId &&
                (!pendingOnly || !m.ReviewedAt.HasValue && !x.Manuscripts.Any(newer => newer.Version > m.Version))));
    }

    private IQueryable<GraduationThesisProject> DefenseProjects(bool pendingOnly = false)
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen &&
            UserScope.IsInRole(SystemRoles.Teacher) && x.DefenseRounds.Any(r =>
                (!pendingOnly || r.Decision == null) &&
                (r.Panel!.Chair!.UserId == userId || r.Panel.Members.Any(m => m.Teacher!.UserId == userId))));
    }

    private Task<ThesisManuscript?> LatestManuscript(Guid projectId, CancellationToken ct) =>
        db.ThesisManuscripts.Where(x => x.ProjectId == projectId).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);

    private static ThesisDefenseDecision? FinalDecision(ThesisDefenseDecision? decision) =>
        decision == ThesisDefenseDecision.Revise ? ThesisDefenseDecision.Passed : decision;

    private async Task<bool> ValidPanelMembers(Guid collegeId, ThesisDefensePanelRequest request, CancellationToken ct)
    {
        var ids = request.MemberIds.Append(request.ChairId).Distinct().ToArray();
        return request.StartsAt != default && ids.Length >= 2 &&
            await EligibleAdvisors(collegeId).CountAsync(x => ids.Contains(x.Id), ct) == ids.Length;
    }

    private static async Task<bool> HasPdfHeader(IFormFile file, CancellationToken ct)
    {
        await using var source = file.OpenReadStream();
        var header = new byte[5];
        return await source.ReadAtLeastAsync(header, header.Length, false, ct) == header.Length &&
            header.AsSpan().SequenceEqual("%PDF-"u8);
    }

    private static ApprovalAttachmentPolicy ManuscriptFilePolicy(string type = ManuscriptAttachmentType) => new()
    {
        ApprovalType = type, AllowedExtensions = ".pdf", MaxFileCount = 1, MaxFileBytes = 50 * 1024 * 1024
    };

    private static void Transition(GraduationThesisProject project, ThesisProgress progress)
    {
        project.Progress = progress;
        project.Revision = Guid.NewGuid();
    }

    private void Notify(Guid recipient, NotificationText title, string thesisTitle, Guid projectId, string tab) =>
        db.Notifications.Add(NotificationText.Create(recipient, title,
            NotificationText.Resource("Notifications.Templates.GraduationTheses.ThesisName", thesisTitle),
            $"/graduation-theses?tab={tab}&workflow={projectId}", NotificationCategory.Approval));
}

public sealed record ThesisReviewerAssignment(Guid ReviewerId, Guid Revision);
public sealed record ThesisDefensePanelRequest([Required, MaxLength(120)] string Name, DateTimeOffset StartsAt,
    [Required, MaxLength(200)] string Location, Guid ChairId, [Required, MaxLength(12)] Guid[] MemberIds, Guid Revision = default);
public sealed record ThesisDefenseSchedule(Guid PanelId, Guid Revision);
public sealed record ThesisDefenseResult(ThesisDefenseDecision Decision, decimal? Score, [MaxLength(1000)] string? Note, Guid Revision);
public sealed record ThesisResultRevision(Guid Id, Guid Revision);
public sealed record ThesisPublishRequest([Required, MinLength(1), MaxLength(50)] ThesisResultRevision[] Results);
