using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;

namespace Jiaowu.Api.Modules.Theses.Application.Commands;

internal sealed class SelectionCommands(AppDbContext context, ICurrentUserDataScope current)
    : ThesisCommand(context, current)
{
    public async Task<ThesisResult> ProposeTopic(Guid id, ThesisTopicRequest request, CancellationToken ct)
    {
        var batch = await SelectionBatches().SingleOrDefaultAsync(x => x.Id == id && x.SelectionEnabled, ct);
        if (batch is null) return new Missing();
        if (batch.SelectionDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlinePassed"));
        var advisor = await EligibleAdvisors(batch.CollegeId).Where(x => x.UserId == UserScope.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (advisor is null) return new Denied();
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Requirements)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicDetailsRequired"));
        db.ThesisTopics.Add(new ThesisTopic { BatchId = id, AdvisorId = advisor.Value, Title = request.Title.Trim(),
            Requirements = request.Requirements.Trim(), Capacity = request.Capacity });
        await NotifyThesisManagers(batch.CollegeId, "Notifications.Templates.GraduationTheses.TopicPending", request.Title.Trim(), SelectionLink(id, "manage"), ct);
        return await Save(ct);
    }

    public async Task<ThesisResult> ReviewTopic(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var topic = await db.ThesisTopics.SingleOrDefaultAsync(x => x.Id == id && ManagedBatches().Any(b => b.Id == x.BatchId), ct);
        if (topic is null) return new Missing();
        if (topic.Revision != request.Revision || topic.Status != ThesisTopicStatus.Pending) return Stale();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicReturnNoteRequired"));
        topic.Status = request.Approved.Value ? ThesisTopicStatus.Approved : ThesisTopicStatus.Returned;
        topic.ReviewNote = request.Note?.Trim();
        topic.Revision = Guid.NewGuid();
        var advisorUser = await db.Teachers.Where(x => x.Id == topic.AdvisorId).Select(x => x.UserId).SingleAsync(ct);
        await NotifyThesisParticipant(advisorUser, "Notifications.Templates.GraduationTheses.TopicReviewed", topic.Title, SelectionLink(topic.BatchId, "advisor"), ct);
        return await Save(ct);
    }

    public async Task<ThesisResult> ReviseTopic(Guid id, ThesisTopicRequest request, CancellationToken ct)
    {
        var topic = await db.ThesisTopics.Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id && x.Advisor!.UserId == UserScope.UserId, ct);
        if (topic is null) return new Missing();
        if (topic.Revision != request.Revision || topic.Status != ThesisTopicStatus.Returned) return Stale();
        if (topic.Batch!.SelectionDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlinePassed"));
        if (!await EligibleAdvisors(topic.Batch.CollegeId).AnyAsync(x => x.Id == topic.AdvisorId, ct)) return new Denied();
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Requirements)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicDetailsRequired"));
        topic.Title = request.Title.Trim(); topic.Requirements = request.Requirements.Trim(); topic.Capacity = request.Capacity;
        topic.Status = ThesisTopicStatus.Pending; topic.ReviewNote = null; topic.Revision = Guid.NewGuid();
        await NotifyThesisManagers(topic.Batch.CollegeId, "Notifications.Templates.GraduationTheses.TopicPending", topic.Title, SelectionLink(topic.BatchId, "manage"), ct);
        return await Save(ct);
    }

    public async Task<ThesisResult> ApplyTopic(Guid id, ThesisSelectionRequest request, CancellationToken ct)
    {
        var project = await db.GraduationThesisProjects.Include(x => x.Batch).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id && x.Student!.UserId == UserScope.UserId, ct);
        if (project is null) return new Missing();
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

    public async Task<ThesisResult> WithdrawSelection(Guid id, ThesisRevision request, CancellationToken ct)
    {
        var application = await db.ThesisSelectionApplications.Include(x => x.Project).ThenInclude(x => x!.Batch)
            .Include(x => x.Topic).SingleOrDefaultAsync(x => x.Id == id && x.Project!.Student!.UserId == UserScope.UserId, ct);
        if (application is null) return new Missing();
        if (application.Revision != request.Revision || application.Status is not (ThesisSelectionStatus.Pending or ThesisSelectionStatus.Accepted)) return Stale();
        if (application.Project!.Batch!.SelectionDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlinePassed"));
        application.Status = ThesisSelectionStatus.Withdrawn;
        TouchSelection(application);
        await NotifySelectionParticipants(application, "Notifications.Templates.GraduationTheses.SelectionWithdrawn", false, ct);
        return await Save(ct);
    }

    public async Task<ThesisResult> AcceptSelection(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var application = await db.ThesisSelectionApplications.Include(x => x.Project).ThenInclude(x => x!.Batch)
            .Include(x => x.Topic).SingleOrDefaultAsync(x => x.Id == id && x.Advisor!.UserId == UserScope.UserId, ct);
        if (application is null) return new Missing();
        if (application.Revision != request.Revision || application.Status != ThesisSelectionStatus.Pending) return Stale();
        if (!await EligibleAdvisors(application.Project!.Batch!.CollegeId).AnyAsync(x => x.Id == application.AdvisorId, ct)) return new Denied();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionRejectNoteRequired"));
        if (request.Approved.Value && application.Topic is { } topic && await db.ThesisSelectionApplications.CountAsync(x => x.TopicId == topic.Id &&
            (x.Status == ThesisSelectionStatus.Accepted || x.Status == ThesisSelectionStatus.Confirmed), ct) >= topic.Capacity) return Error(SharedResourceText.Get("GraduationTheses.Messages.TopicCapacityFull"));
        application.Status = request.Approved.Value ? ThesisSelectionStatus.Accepted : ThesisSelectionStatus.Rejected;
        application.AdvisorNote = request.Note?.Trim(); TouchSelection(application);
        await NotifySelectionParticipants(application, "Notifications.Templates.GraduationTheses.SelectionAdvisorReviewed", request.Approved.Value, ct);
        return await Save(ct);
    }

    public async Task<ThesisResult> ConfirmSelection(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var application = await db.ThesisSelectionApplications.Include(x => x.Project).ThenInclude(x => x!.Batch)
            .Include(x => x.Topic).SingleOrDefaultAsync(x => x.Id == id && ManagedBatches().Any(b => b.Id == x.Project!.BatchId), ct);
        if (application is null) return new Missing();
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
