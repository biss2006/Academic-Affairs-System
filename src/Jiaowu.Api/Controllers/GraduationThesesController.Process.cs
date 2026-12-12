using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    private async Task<bool> ProcessGate(Guid id, ThesisProcessKind kind, CancellationToken ct)
    {
        if (!await db.GraduationThesisProjects.AnyAsync(x => x.Id == id && x.Batch!.ProcessManagementEnabled, ct)) return true;
        return await HasApprovedProcessRecord(id, kind, ct);
    }

    private async Task<bool> HasApprovedProcessRecord(Guid id, ThesisProcessKind kind, CancellationToken ct)
    {
        return await db.ThesisProcessRecords.Where(x => x.ProjectId == id && x.Kind == kind && !x.IsSuperseded &&
            x.AssignmentTitle == x.Project!.Title && x.AssignmentAdvisorId == x.Project.AdvisorId)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => (ThesisProcessStatus?)x.Status).FirstOrDefaultAsync(ct) == ThesisProcessStatus.Approved;
    }

    [HttpGet("projects/{id:guid}/process")]
    public async Task<IActionResult> ProcessDetails(Guid id, CancellationToken ct)
    {
        var project = await AccessibleProjects().AsNoTracking().Include(x => x.Batch).Include(x => x.Student).Include(x => x.Advisor)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        var student = UserScope.IsInRole(SystemRoles.Student) && project.Student!.UserId == UserScope.UserId &&
            !project.Student.IsArchived && project.Student.Status == StudentStatus.Active;
        var advisor = UserScope.IsInRole(SystemRoles.Teacher) && project.Advisor?.UserId == UserScope.UserId &&
            project.Student!.UserId != UserScope.UserId && !project.Advisor.IsArchived && project.Advisor.Status == TeacherStatus.Active;
        var manages = ManagesTheses && await ManagedBatches().AnyAsync(x => x.Id == project.BatchId, ct);
        var taskReady = await HasApprovedProcessRecord(id, ThesisProcessKind.TaskBook, ct);
        var midtermReady = await HasApprovedProcessRecord(id, ThesisProcessKind.Midterm, ct);
        return Ok(new { project.Id, project.BatchId, project.Title, project.Revision, project.Batch!.ProcessManagementEnabled,
            IsStudent = student, IsAdvisor = advisor, CanManage = manages, TaskReady = taskReady, MidtermReady = midtermReady,
            CanEdit = project.ResultPublishedAt is null && project.Title is not null,
            CanChange = project.ProposalStatus != ThesisProposalStatus.Pending && !await db.ThesisManuscripts.AnyAsync(x => x.ProjectId == id, ct),
            CanSubmitMidterm = project.ProposalStatus == ThesisProposalStatus.Approved && !midtermReady,
            ProposalDeadline = project.ProposalDeadlineOverride ?? project.Batch.ProposalDeadline,
            ManuscriptDeadline = project.ManuscriptDeadlineOverride ?? project.Batch.ManuscriptDeadline,
            Records = await db.ThesisProcessRecords.AsNoTracking().Where(x => x.ProjectId == id)
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(x => new {
                    x.Id, x.Kind, x.Status, x.Content, x.CreatedAt, x.Revision, x.AssignmentTitle,
                    CreatedByName = db.Users.Where(u => u.Id == x.CreatedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
                    x.ProposedTitle, x.ProposedAdvisorId, x.ExtendProposal, x.RequestedDeadline,
                    x.AdvisorNote, x.AdvisorReviewedAt, x.CollegeNote, x.CollegeReviewedAt,
                    CanWithdraw = (student || advisor) && x.CreatedByUserId == UserScope.UserId && !x.IsSuperseded &&
                        project.ResultPublishedAt == null && x.AssignmentTitle == project.Title && x.AssignmentAdvisorId == project.AdvisorId &&
                        (x.Status == ThesisProcessStatus.Pending || x.Status == ThesisProcessStatus.AwaitingCollege),
                    IsCurrentAssignment = !x.IsSuperseded && x.AssignmentTitle == project.Title && x.AssignmentAdvisorId == project.AdvisorId
                }).ToListAsync(ct) });
    }

    [HttpPost("projects/{id:guid}/process")]
    public async Task<IActionResult> CreateProcessRecord(Guid id, ThesisProcessCreate request, CancellationToken ct)
    {
        var project = await AccessibleProjects().Include(x => x.Batch).Include(x => x.Student).Include(x => x.Advisor)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision) return Stale();
        if (!Enum.IsDefined(request.Kind) || string.IsNullOrWhiteSpace(request.Content)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProcessContentRequired"));
        if (project.Title is null || project.AdvisorId is null || project.ResultPublishedAt.HasValue) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProcessStageInvalid"));
        var student = UserScope.IsInRole(SystemRoles.Student) && project.Student!.UserId == UserScope.UserId &&
            !project.Student.IsArchived && project.Student.Status == StudentStatus.Active;
        var advisor = UserScope.IsInRole(SystemRoles.Teacher) && project.Advisor!.UserId == UserScope.UserId &&
            project.Student!.UserId != UserScope.UserId && !project.Advisor.IsArchived && project.Advisor.Status == TeacherStatus.Active;
        if (request.Kind == ThesisProcessKind.TaskBook ? !advisor : request.Kind == ThesisProcessKind.Guidance ? !student && !advisor : !student) return Forbid();
        if (request.Kind != ThesisProcessKind.Guidance && await db.ThesisProcessRecords.AnyAsync(x => x.ProjectId == id && x.Kind == request.Kind && !x.IsSuperseded &&
            x.AssignmentTitle == project.Title && x.AssignmentAdvisorId == project.AdvisorId &&
            (x.Status == ThesisProcessStatus.Pending || x.Status == ThesisProcessStatus.AwaitingCollege), ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProcessAlreadyPending"));
        if (request.Kind == ThesisProcessKind.TaskBook && (project.ProposalStatus != ThesisProposalStatus.NotSubmitted && project.ProposalStatus != ThesisProposalStatus.Returned ||
            await db.ThesisProcessRecords.AnyAsync(x => x.ProjectId == id && !x.IsSuperseded && x.Kind == ThesisProcessKind.TaskBook && x.Status == ThesisProcessStatus.Approved && x.AssignmentTitle == project.Title && x.AssignmentAdvisorId == project.AdvisorId, ct)))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.TaskBookAlreadyConfirmed"));
        if (request.Kind == ThesisProcessKind.Midterm && (project.ProposalStatus != ThesisProposalStatus.Approved || await HasApprovedProcessRecord(id, ThesisProcessKind.Midterm, ct)))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.MidtermStageInvalid"));
        if (request.Kind == ThesisProcessKind.Extension)
        {
            var current = request.ExtendProposal ? project.ProposalDeadlineOverride ?? project.Batch!.ProposalDeadline : project.ManuscriptDeadlineOverride ?? project.Batch!.ManuscriptDeadline;
            if (request.RequestedDeadline is null || request.RequestedDeadline < SchoolToday || current is null || request.RequestedDeadline <= current)
                return Error(SharedResourceText.Get("GraduationTheses.Messages.ExtensionDateInvalid"));
            if (request.ExtendProposal && project.ProposalStatus == ThesisProposalStatus.Approved) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalExtensionUnnecessary"));
            if (request.ExtendProposal && (project.ManuscriptDeadlineOverride ?? project.Batch!.ManuscriptDeadline) is { } paperDeadline && request.RequestedDeadline > paperDeadline)
                return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalExtensionBeyondManuscript"));
        }
        if (request.Kind == ThesisProcessKind.AssignmentChange)
        {
            if (project.ProposalStatus == ThesisProposalStatus.Pending || await db.ThesisManuscripts.AnyAsync(x => x.ProjectId == id, ct))
                return Error(SharedResourceText.Get("GraduationTheses.Messages.ChangeDuringReviewUnavailable"));
            if (string.IsNullOrWhiteSpace(request.ProposedTitle) || !await EligibleAdvisors(project.Batch!.CollegeId).AnyAsync(x => x.Id == request.ProposedAdvisorId && x.UserId != project.Student!.UserId, ct))
                return Error(SharedResourceText.Get("GraduationTheses.Messages.NewTitleAdvisorRequired"));
            if (request.ProposedTitle.Trim() == project.Title && request.ProposedAdvisorId == project.AdvisorId) return Error(SharedResourceText.Get("GraduationTheses.Messages.TitleAdvisorUnchanged"));
        }
        db.ThesisProcessRecords.Add(new ThesisProcessRecord {
            ProjectId = id, Kind = request.Kind, Content = request.Content.Trim(), CreatedByUserId = UserScope.UserId,
            AssignmentTitle = project.Title, AssignmentAdvisorId = project.AdvisorId.Value,
            Status = request.Kind == ThesisProcessKind.Guidance ? ThesisProcessStatus.Approved : ThesisProcessStatus.Pending,
            ProposedTitle = request.Kind == ThesisProcessKind.AssignmentChange ? request.ProposedTitle?.Trim() : null,
            ProposedAdvisorId = request.Kind == ThesisProcessKind.AssignmentChange ? request.ProposedAdvisorId : null,
            ExtendProposal = request.ExtendProposal, RequestedDeadline = request.Kind == ThesisProcessKind.Extension ? request.RequestedDeadline : null
        });
        project.Revision = Guid.NewGuid();
        var recipient = request.Kind == ThesisProcessKind.TaskBook ? project.Student!.UserId : project.Advisor!.UserId;
        var recipientTab = request.Kind == ThesisProcessKind.TaskBook ? "student" : "advisor";
        if (request.Kind == ThesisProcessKind.Guidance && advisor) { recipient = project.Student!.UserId; recipientTab = "student"; }
        await NotifyThesisParticipant(recipient, request.Kind == ThesisProcessKind.Guidance
            ? "Notifications.Templates.GraduationTheses.GuidanceAdded" : "Notifications.Templates.GraduationTheses.ProcessPending", project.Title, ProcessLink(id, recipientTab), ct);
        return await Save(ct);
    }

    [HttpPost("projects/{id:guid}/process/{recordId:guid}/withdraw")]
    public async Task<IActionResult> WithdrawProcess(Guid id, Guid recordId, ThesisRevision request, CancellationToken ct)
    {
        var project = await AccessibleProjects().Include(x => x.Student).Include(x => x.Advisor).Include(x => x.Batch)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        var record = await db.ThesisProcessRecords.SingleOrDefaultAsync(x => x.Id == recordId && x.ProjectId == id, ct);
        if (record is null) return NotFound();
        var student = UserScope.IsInRole(SystemRoles.Student) && project.Student!.UserId == UserScope.UserId &&
            !project.Student.IsArchived && project.Student.Status == StudentStatus.Active;
        var advisor = UserScope.IsInRole(SystemRoles.Teacher) && project.Advisor?.UserId == UserScope.UserId &&
            project.Student!.UserId != UserScope.UserId && !project.Advisor.IsArchived && project.Advisor.Status == TeacherStatus.Active;
        if (record.CreatedByUserId != UserScope.UserId || !student && !advisor) return Forbid();
        if (record.Revision != request.Revision || record.IsSuperseded || project.ResultPublishedAt.HasValue ||
            record.AssignmentTitle != project.Title || record.AssignmentAdvisorId != project.AdvisorId ||
            record.Status is not (ThesisProcessStatus.Pending or ThesisProcessStatus.AwaitingCollege)) return Stale();
        var collegePending = record.Status == ThesisProcessStatus.AwaitingCollege;
        record.Status = ThesisProcessStatus.Withdrawn;
        record.Revision = Guid.NewGuid(); project.Revision = Guid.NewGuid();
        await NotifyThesisParticipant(student ? project.Advisor!.UserId : project.Student!.UserId,
            "Notifications.Templates.GraduationTheses.ProcessWithdrawn", project.Title!, ProcessLink(id, student ? "advisor" : "student"), ct);
        if (collegePending)
            await NotifyThesisManagers(project.Batch!.CollegeId, "Notifications.Templates.GraduationTheses.ProcessWithdrawn", project.Title!, ProcessLink(id, "manage"), ct);
        return await Save(ct);
    }

    [HttpPost("projects/{id:guid}/process/{recordId:guid}/{operation}")]
    public async Task<IActionResult> ReviewProcess(Guid id, Guid recordId, string operation, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await AccessibleProjects().Include(x => x.Batch).Include(x => x.Student).Include(x => x.Advisor).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        var record = await db.ThesisProcessRecords.SingleOrDefaultAsync(x => x.Id == recordId && x.ProjectId == id, ct);
        if (record is null) return NotFound();
        if (record.Revision != request.Revision || record.IsSuperseded || record.AssignmentTitle != project.Title || record.AssignmentAdvisorId != project.AdvisorId || project.ResultPublishedAt.HasValue) return Stale();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ReturnReasonRequired"));
        var now = DateTime.UtcNow;
        if (operation == "acknowledge" && record.Kind == ThesisProcessKind.TaskBook)
        {
            if (!UserScope.IsInRole(SystemRoles.Student) || project.Student!.UserId != UserScope.UserId || project.Student.IsArchived || project.Student.Status != StudentStatus.Active) return Forbid();
            if (record.Status != ThesisProcessStatus.Pending) return Stale();
            record.Status = request.Approved.Value ? ThesisProcessStatus.Approved : ThesisProcessStatus.Returned;
            record.AdvisorNote = request.Note?.Trim(); record.AdvisorReviewedAt = now; record.AdvisorReviewedByUserId = UserScope.UserId;
        }
        else if (operation == "advisor-review" && record.Kind is ThesisProcessKind.Midterm or ThesisProcessKind.Extension or ThesisProcessKind.AssignmentChange)
        {
            if (!UserScope.IsInRole(SystemRoles.Teacher) || project.Advisor!.UserId != UserScope.UserId || project.Student!.UserId == UserScope.UserId || project.Advisor.IsArchived || project.Advisor.Status != TeacherStatus.Active) return Forbid();
            if (record.Status != ThesisProcessStatus.Pending) return Stale();
            record.Status = !request.Approved.Value ? ThesisProcessStatus.Returned : record.Kind == ThesisProcessKind.Midterm ? ThesisProcessStatus.Approved : ThesisProcessStatus.AwaitingCollege;
            record.AdvisorNote = request.Note?.Trim(); record.AdvisorReviewedAt = now; record.AdvisorReviewedByUserId = UserScope.UserId;
        }
        else if (operation == "college-review" && record.Kind is ThesisProcessKind.Extension or ThesisProcessKind.AssignmentChange)
        {
            if (!ManagesTheses || !await ManagedBatches().AnyAsync(x => x.Id == project.BatchId, ct)) return Forbid();
            if (record.Status != ThesisProcessStatus.AwaitingCollege) return Stale();
            if (request.Approved.Value)
            {
                if (record.Kind == ThesisProcessKind.Extension)
                {
                    var deadline = record.ExtendProposal ? project.ProposalDeadlineOverride ?? project.Batch!.ProposalDeadline : project.ManuscriptDeadlineOverride ?? project.Batch!.ManuscriptDeadline;
                    if (record.RequestedDeadline < SchoolToday || deadline is null || record.RequestedDeadline <= deadline) return Error(SharedResourceText.Get("GraduationTheses.Messages.ExtensionExpired"));
                    if (record.ExtendProposal && project.ProposalStatus == ThesisProposalStatus.Approved) return Error(SharedResourceText.Get("GraduationTheses.Messages.ApprovedProposalExtensionUnnecessary"));
                    if (record.ExtendProposal && (project.ManuscriptDeadlineOverride ?? project.Batch!.ManuscriptDeadline) is { } paperDeadline && record.RequestedDeadline > paperDeadline)
                        return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalExtensionBeyondManuscript"));
                    if (record.ExtendProposal) project.ProposalDeadlineOverride = record.RequestedDeadline;
                    else project.ManuscriptDeadlineOverride = record.RequestedDeadline;
                }
                else
                {
                    if (project.ProposalStatus == ThesisProposalStatus.Pending || await db.ThesisManuscripts.AnyAsync(x => x.ProjectId == id, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ChangeStageInvalid"));
                    if (!await EligibleAdvisors(project.Batch!.CollegeId).AnyAsync(x => x.Id == record.ProposedAdvisorId && x.UserId != project.Student!.UserId, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.NewAdvisorUnavailable"));
                    db.ThesisAssignmentChanges.Add(new ThesisAssignmentChange { ProjectId = id, PreviousTitle = project.Title,
                        PreviousAdvisorId = project.AdvisorId, Title = record.ProposedTitle!, AdvisorId = record.ProposedAdvisorId!.Value,
                        ChangedByUserId = UserScope.UserId, Reason = record.Content });
                    await SupersedeProcessRecords(id, ct);
                    project.Title = record.ProposedTitle; project.AdvisorId = record.ProposedAdvisorId;
                    project.ProposalStatus = ThesisProposalStatus.NotSubmitted; project.Progress = ThesisProgress.AwaitingManuscript;
                    var selections = await db.ThesisSelectionApplications.Include(x => x.Topic).Where(x => x.ProjectId == id && x.Status == ThesisSelectionStatus.Confirmed).ToListAsync(ct);
                    foreach (var selection in selections) { selection.Status = ThesisSelectionStatus.Withdrawn; selection.CollegeNote = record.Content; selection.Revision = Guid.NewGuid(); if (selection.Topic is not null) selection.Topic.Revision = Guid.NewGuid(); }
                }
            }
            record.Status = request.Approved.Value ? ThesisProcessStatus.Approved : ThesisProcessStatus.Returned;
            record.CollegeNote = request.Note?.Trim(); record.CollegeReviewedAt = now; record.CollegeReviewedByUserId = UserScope.UserId;
        }
        else return BadRequest();
        record.Revision = Guid.NewGuid(); project.Revision = Guid.NewGuid();
        var recipientUser = operation == "acknowledge" ? project.Advisor!.UserId : project.Student!.UserId;
        await NotifyThesisParticipant(recipientUser, "Notifications.Templates.GraduationTheses.ProcessReviewed", project.Title!, ProcessLink(id, operation == "acknowledge" ? "advisor" : "student"), ct);
        if (record.Status == ThesisProcessStatus.AwaitingCollege)
            await NotifyThesisManagers(project.Batch!.CollegeId, "Notifications.Templates.GraduationTheses.ProcessCollegePending", project.Title!, ProcessLink(id, "manage"), ct);
        if (operation == "college-review" && request.Approved.Value && record.Kind == ThesisProcessKind.AssignmentChange)
        {
            var newAdvisorUser = await db.Teachers.Where(x => x.Id == project.AdvisorId).Select(x => x.UserId).SingleAsync(ct);
            await NotifyThesisParticipant(newAdvisorUser, "Notifications.Templates.GraduationTheses.ProcessPending", project.Title!, ProcessLink(id, "advisor"), ct);
        }
        return await Save(ct);
    }

    private async Task SupersedeProcessRecords(Guid id, CancellationToken ct)
    {
        foreach (var record in await db.ThesisProcessRecords.Where(x => x.ProjectId == id && !x.IsSuperseded).ToListAsync(ct))
        { record.IsSuperseded = true; record.Revision = Guid.NewGuid(); }
    }
}

public sealed record ThesisProcessCreate(Guid Revision, ThesisProcessKind Kind, [Required, MaxLength(4000)] string Content,
    [MaxLength(200)] string? ProposedTitle = null, Guid? ProposedAdvisorId = null, bool ExtendProposal = false, DateOnly? RequestedDeadline = null);
