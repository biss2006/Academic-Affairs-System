using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;
using static Jiaowu.Api.Modules.Theses.Domain.ThesisRules;

namespace Jiaowu.Api.Modules.Theses.Application.Queries;

internal sealed class WorkflowQueries(AppDbContext context, ICurrentUserDataScope current)
    : ThesisAccess(context, current)
{
    public async Task<ThesisResult> Workflow(Guid id, CancellationToken ct)
    {
        var primary = await AccessibleProjects().AnyAsync(x => x.Id == id, ct);
        var reviewer = await ReviewProjects().AnyAsync(x => x.Id == id, ct);
        var panelMember = await DefenseProjects().AnyAsync(x => x.Id == id, ct);
        if (!primary && !reviewer && !panelMember) return new Missing();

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
        return new Data(new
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

    public async Task<ThesisResult> DefensePanels(Guid id, CancellationToken ct)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return new Missing();
        return new Data(await db.ThesisDefensePanels.AsNoTracking().Where(x => x.BatchId == id)
            .OrderBy(x => x.StartsAt).ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id, x.Revision, x.Name, x.StartsAt, x.Location, x.ChairId, ChairName = x.Chair!.Name,
                AssignedCount = x.Rounds.Count,
                CanEdit = !x.Rounds.Any(r => r.Decision != null),
                Members = x.Members.Select(m => new { Id = m.TeacherId, m.Teacher!.Name }).ToList()
            }).ToListAsync(ct));
    }

    public async Task<ThesisResult> BatchResults(Guid id, int page = 1, CancellationToken ct = default)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return new Missing();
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
        return new Data(new { items, total, page, pageSize });
    }
}
