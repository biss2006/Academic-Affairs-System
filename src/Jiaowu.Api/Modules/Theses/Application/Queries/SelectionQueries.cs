using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;

namespace Jiaowu.Api.Modules.Theses.Application.Queries;

internal sealed class SelectionQueries(AppDbContext context, ICurrentUserDataScope current)
    : ThesisAccess(context, current)
{
    public async Task<ThesisResult> SelectionBatchList(CancellationToken ct) => new Data(await SelectionBatches()
        .Where(x => x.SelectionEnabled).OrderByDescending(x => x.GraduationYear)
        .Select(x => new { x.Id, x.Name, x.SelectionDeadline }).ToListAsync(ct));

    public async Task<ThesisResult> SelectionDetails(Guid id, CancellationToken ct)
    {
        var batch = await SelectionBatches().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.SelectionEnabled, ct);
        if (batch is null) return new Missing();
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
        return new Data(new { batch.SelectionDeadline, CanManage = manager, CanPropose = advisor.HasValue,
            IsClosed = batch.SelectionDeadline < SchoolToday, Project = project, Topics = topics, Applications = applications });
    }
}
