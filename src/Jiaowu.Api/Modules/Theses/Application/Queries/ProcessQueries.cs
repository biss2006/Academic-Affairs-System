using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;

namespace Jiaowu.Api.Modules.Theses.Application.Queries;

internal sealed class ProcessQueries(AppDbContext context, ICurrentUserDataScope current)
    : ThesisAccess(context, current)
{
    public async Task<ThesisResult> ProcessDetails(Guid id, CancellationToken ct)
    {
        var project = await AccessibleProjects().AsNoTracking().Include(x => x.Batch).Include(x => x.Student).Include(x => x.Advisor)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        var student = UserScope.IsInRole(SystemRoles.Student) && project.Student!.UserId == UserScope.UserId &&
            !project.Student.IsArchived && project.Student.Status == StudentStatus.Active;
        var advisor = UserScope.IsInRole(SystemRoles.Teacher) && project.Advisor?.UserId == UserScope.UserId &&
            project.Student!.UserId != UserScope.UserId && !project.Advisor.IsArchived && project.Advisor.Status == TeacherStatus.Active;
        var manages = ManagesTheses && await ManagedBatches().AnyAsync(x => x.Id == project.BatchId, ct);
        var taskReady = await HasApprovedProcessRecord(id, ThesisProcessKind.TaskBook, ct);
        var midtermReady = await HasApprovedProcessRecord(id, ThesisProcessKind.Midterm, ct);
        return new Data(new { project.Id, project.BatchId, project.Title, project.Revision, project.Batch!.ProcessManagementEnabled,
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
}
