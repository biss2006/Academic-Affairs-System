using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    private IQueryable<GraduationThesisBatch> SelectionBatches()
    {
        var uid = UserScope.UserId;
        var manager = ManagesTheses;
        var college = UserScope.RestrictedCollegeId;
        var teacher = UserScope.IsInRole(SystemRoles.Teacher);
        var student = UserScope.IsInRole(SystemRoles.Student);
        return db.GraduationThesisBatches.Where(b =>
            manager && (!college.HasValue || b.CollegeId == college) || b.SelectionEnabled && (
                teacher && db.Teachers.Any(t => t.UserId == uid && t.CollegeId == b.CollegeId && !t.IsArchived && t.Status == TeacherStatus.Active) ||
                student && b.Projects.Any(p => p.Student!.UserId == uid)));
    }

    [HttpGet("selection-batches")]
    public async Task<IActionResult> SelectionBatchList(CancellationToken ct) => Ok(await SelectionBatches()
        .Where(x => x.SelectionEnabled).OrderByDescending(x => x.GraduationYear)
        .Select(x => new { x.Id, x.Name, x.SelectionDeadline }).ToListAsync(ct));

    [HttpGet("batches/{id:guid}/selection")]
    public async Task<IActionResult> SelectionDetails(Guid id, CancellationToken ct)
    {
        var batch = await SelectionBatches().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.SelectionEnabled, ct);
        if (batch is null) return NotFound();
        var uid = UserScope.UserId;
        var manager = ManagesTheses && await ManagedBatches().AnyAsync(x => x.Id == id, ct);
        var advisor = UserScope.IsInRole(SystemRoles.Teacher)
            ? await EligibleAdvisors(batch.CollegeId).Where(x => x.UserId == uid).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct) : null;
        var project = UserScope.IsInRole(SystemRoles.Student) ? await db.GraduationThesisProjects.AsNoTracking()
            .Where(x => x.BatchId == id && x.Student!.UserId == uid).Select(x => new { x.Id, x.Revision, x.Title, x.AdvisorId }).SingleOrDefaultAsync(ct) : null;
        var topics = await db.ThesisTopics.AsNoTracking().Where(x => x.BatchId == id &&
            (manager || x.Status == ThesisTopicStatus.Approved || x.AdvisorId == advisor))
            .OrderBy(x => x.Title).Select(x => new
            {
                x.Id, x.Title, x.Requirements, x.Capacity, x.Status, x.ReviewNote, x.Revision, x.AdvisorId, AdvisorName = x.Advisor!.Name,
                IsMine = x.AdvisorId == advisor,
                Occupied = db.ThesisSelectionApplications.Count(a => a.TopicId == x.Id &&
                    (a.Status == ThesisSelectionStatus.Accepted || a.Status == ThesisSelectionStatus.Confirmed))
            }).ToListAsync(ct);
        var applications = await db.ThesisSelectionApplications.AsNoTracking().Where(x => x.Project!.BatchId == id &&
            (manager || x.AdvisorId == advisor || UserScope.IsInRole(SystemRoles.Student) && x.Project.Student!.UserId == uid))
            .OrderByDescending(x => x.CreatedAt).Select(x => new
            {
                x.Id, x.Title, x.Statement, x.TopicId, x.Status, x.Revision, x.AdvisorNote, x.CollegeNote,
                x.ProjectId, StudentName = x.Project!.Student!.Name, StudentNumber = x.Project.Student.StudentNumber,
                AdvisorName = x.Advisor!.Name, IsMine = x.Project.Student.UserId == uid, IsAdvisor = x.AdvisorId == advisor
            }).ToListAsync(ct);
        return Ok(new { batch.SelectionDeadline, CanManage = manager, CanPropose = advisor.HasValue,
            IsClosed = batch.SelectionDeadline < SchoolToday, Project = project, Topics = topics, Applications = applications });
    }

    [HttpPost("batches/{id:guid}/topics")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> ProposeTopic(Guid id, ThesisTopicRequest request, CancellationToken ct)
    {
        var batch = await SelectionBatches().SingleOrDefaultAsync(x => x.Id == id && x.SelectionEnabled, ct);
        if (batch is null) return NotFound();
        if (batch.SelectionDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlinePassed"));
        var advisor = await EligibleAdvisors(batch.CollegeId).Where(x => x.UserId == UserScope.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (advisor is null) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Requirements)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicDetailsRequired"));
        db.ThesisTopics.Add(new ThesisTopic { BatchId = id, AdvisorId = advisor.Value, Title = request.Title.Trim(),
            Requirements = request.Requirements.Trim(), Capacity = request.Capacity });
        await NotifyThesisManagers(batch.CollegeId, "Notifications.Templates.GraduationTheses.TopicPending", request.Title.Trim(), SelectionLink(id, "manage"), ct);
        return await Save(ct);
    }

    [HttpPost("topics/{id:guid}/review")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> ReviewTopic(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var topic = await db.ThesisTopics.SingleOrDefaultAsync(x => x.Id == id && ManagedBatches().Any(b => b.Id == x.BatchId), ct);
        if (topic is null) return NotFound();
        if (topic.Revision != request.Revision || topic.Status != ThesisTopicStatus.Pending) return Stale();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicReturnNoteRequired"));
        topic.Status = request.Approved.Value ? ThesisTopicStatus.Approved : ThesisTopicStatus.Returned;
        topic.ReviewNote = request.Note?.Trim();
        topic.Revision = Guid.NewGuid();
        var advisorUser = await db.Teachers.Where(x => x.Id == topic.AdvisorId).Select(x => x.UserId).SingleAsync(ct);
        await NotifyThesisParticipant(advisorUser, "Notifications.Templates.GraduationTheses.TopicReviewed", topic.Title, SelectionLink(topic.BatchId, "advisor"), ct);
        return await Save(ct);
    }

    [HttpPut("topics/{id:guid}")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> ReviseTopic(Guid id, ThesisTopicRequest request, CancellationToken ct)
    {
        var topic = await db.ThesisTopics.Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id && x.Advisor!.UserId == UserScope.UserId, ct);
        if (topic is null) return NotFound();
        if (topic.Revision != request.Revision || topic.Status != ThesisTopicStatus.Returned) return Stale();
        if (topic.Batch!.SelectionDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlinePassed"));
        if (!await EligibleAdvisors(topic.Batch.CollegeId).AnyAsync(x => x.Id == topic.AdvisorId, ct)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Requirements)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicDetailsRequired"));
        topic.Title = request.Title.Trim(); topic.Requirements = request.Requirements.Trim(); topic.Capacity = request.Capacity;
        topic.Status = ThesisTopicStatus.Pending; topic.ReviewNote = null; topic.Revision = Guid.NewGuid();
        await NotifyThesisManagers(topic.Batch.CollegeId, "Notifications.Templates.GraduationTheses.TopicPending", topic.Title, SelectionLink(topic.BatchId, "manage"), ct);
        return await Save(ct);
    }

    [HttpPost("projects/{id:guid}/selection-applications")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> ApplyTopic(Guid id, ThesisSelectionRequest request, CancellationToken ct)
    {
        var project = await db.GraduationThesisProjects.Include(x => x.Batch).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id && x.Student!.UserId == UserScope.UserId, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision) return Stale();
        if (!project.Batch!.SelectionEnabled || project.Batch.SelectionDeadline < SchoolToday || project.Title is not null ||
            project.ProposalStatus != ThesisProposalStatus.NotSubmitted || project.Student!.IsArchived || project.Student.Status != StudentStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionStageInvalid"));
        if (await db.ThesisSelectionApplications.AnyAsync(x => x.ProjectId == id &&
            (x.Status == ThesisSelectionStatus.Pending || x.Status == ThesisSelectionStatus.Accepted || x.Status == ThesisSelectionStatus.Confirmed), ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionAlreadyPending"));
        var title = request.Title?.Trim();
        var advisorId = request.AdvisorId;
        if (request.TopicId is { } topicId)
        {
            var topic = await db.ThesisTopics.SingleOrDefaultAsync(x => x.Id == topicId && x.BatchId == project.BatchId && x.Status == ThesisTopicStatus.Approved, ct);
            if (topic is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.PublishedTopicRequired"));
            title = topic.Title; advisorId = topic.AdvisorId;
        }
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(request.Statement)) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionStatementRequired"));
        if (!await EligibleAdvisors(project.Batch.CollegeId).AnyAsync(x => x.Id == advisorId && x.UserId != UserScope.UserId, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionAdvisorRequired"));
        db.ThesisSelectionApplications.Add(new ThesisSelectionApplication { ProjectId = id, TopicId = request.TopicId,
            AdvisorId = advisorId, Title = title, Statement = request.Statement.Trim() });
        project.Revision = Guid.NewGuid();
        var advisorUser = await db.Teachers.Where(x => x.Id == advisorId).Select(x => x.UserId).SingleAsync(ct);
        await NotifyThesisParticipant(advisorUser, "Notifications.Templates.GraduationTheses.SelectionAdvisorPending", title, SelectionLink(project.BatchId, "advisor"), ct);
        return await Save(ct);
    }

    [HttpPost("selection-applications/{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> WithdrawSelection(Guid id, ThesisRevision request, CancellationToken ct)
    {
        var application = await db.ThesisSelectionApplications.Include(x => x.Project).ThenInclude(x => x!.Batch)
            .Include(x => x.Topic).SingleOrDefaultAsync(x => x.Id == id && x.Project!.Student!.UserId == UserScope.UserId, ct);
        if (application is null) return NotFound();
        if (application.Revision != request.Revision || application.Status is not (ThesisSelectionStatus.Pending or ThesisSelectionStatus.Accepted)) return Stale();
        if (application.Project!.Batch!.SelectionDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlinePassed"));
        application.Status = ThesisSelectionStatus.Withdrawn;
        TouchSelection(application);
        await NotifySelectionParticipants(application, "Notifications.Templates.GraduationTheses.SelectionWithdrawn", false, ct);
        return await Save(ct);
    }

    [HttpPost("selection-applications/{id:guid}/advisor-review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> AcceptSelection(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var application = await db.ThesisSelectionApplications.Include(x => x.Project).ThenInclude(x => x!.Batch)
            .Include(x => x.Topic).SingleOrDefaultAsync(x => x.Id == id && x.Advisor!.UserId == UserScope.UserId, ct);
        if (application is null) return NotFound();
        if (application.Revision != request.Revision || application.Status != ThesisSelectionStatus.Pending) return Stale();
        if (!await EligibleAdvisors(application.Project!.Batch!.CollegeId).AnyAsync(x => x.Id == application.AdvisorId, ct)) return Forbid();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionRejectNoteRequired"));
        if (request.Approved.Value && application.Topic is { } topic && await db.ThesisSelectionApplications.CountAsync(x => x.TopicId == topic.Id &&
            (x.Status == ThesisSelectionStatus.Accepted || x.Status == ThesisSelectionStatus.Confirmed), ct) >= topic.Capacity) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicCapacityFull"));
        application.Status = request.Approved.Value ? ThesisSelectionStatus.Accepted : ThesisSelectionStatus.Rejected;
        application.AdvisorNote = request.Note?.Trim(); TouchSelection(application);
        await NotifySelectionParticipants(application, "Notifications.Templates.GraduationTheses.SelectionAdvisorReviewed", request.Approved.Value, ct);
        return await Save(ct);
    }

    [HttpPost("selection-applications/{id:guid}/confirm")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> ConfirmSelection(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var application = await db.ThesisSelectionApplications.Include(x => x.Project).ThenInclude(x => x!.Batch)
            .Include(x => x.Topic).SingleOrDefaultAsync(x => x.Id == id && ManagedBatches().Any(b => b.Id == x.Project!.BatchId), ct);
        if (application is null) return NotFound();
        if (application.Revision != request.Revision || application.Status != ThesisSelectionStatus.Accepted) return Stale();
        var project = application.Project!;
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionReturnNoteRequired"));
        if (project.Title is not null || project.ProposalStatus != ThesisProposalStatus.NotSubmitted) return Stale();
        if (request.Approved.Value)
        {
            if (!await db.Students.AnyAsync(x => x.Id == project.StudentId && !x.IsArchived && x.Status == StudentStatus.Active, ct))
                return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionStudentIneligible"));
            if (!await EligibleAdvisors(project.Batch!.CollegeId).AnyAsync(x => x.Id == application.AdvisorId, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionAdvisorUnavailable"));
            project.Title = application.Title; project.AdvisorId = application.AdvisorId;
            db.ThesisAssignmentChanges.Add(new ThesisAssignmentChange { ProjectId = project.Id, Title = application.Title,
                AdvisorId = application.AdvisorId, ChangedByUserId = UserScope.UserId, Reason = SharedResourceText.GetDefault("GraduationTheses.Messages.CollegeSelectionConfirmation") });
        }
        application.Status = request.Approved.Value ? ThesisSelectionStatus.Confirmed : ThesisSelectionStatus.Rejected;
        application.CollegeNote = request.Note?.Trim(); TouchSelection(application);
        await NotifySelectionParticipants(application, "Notifications.Templates.GraduationTheses.SelectionCollegeReviewed", false, ct);
        return await Save(ct);
    }

    private static void TouchSelection(ThesisSelectionApplication application)
    {
        application.Revision = Guid.NewGuid();
        application.Project!.Revision = Guid.NewGuid();
        if (application.Topic is not null) application.Topic.Revision = Guid.NewGuid();
    }
}

public sealed record ThesisTopicRequest([Required, MaxLength(200)] string Title, [Required, MaxLength(4000)] string Requirements,
    [Range(1, 100)] int Capacity, Guid? Revision = null);
public sealed record ThesisSelectionRequest(Guid Revision, Guid? TopicId, Guid AdvisorId,
    [MaxLength(200)] string? Title, [Required, MaxLength(4000)] string Statement);
