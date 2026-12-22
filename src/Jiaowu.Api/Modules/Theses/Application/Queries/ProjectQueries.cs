using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;

namespace Jiaowu.Api.Modules.Theses.Application.Queries;

internal sealed class ProjectQueries(AppDbContext context, ICurrentUserDataScope current)
    : ThesisAccess(context, current)
{
    public async Task<ThesisResult> Batches(CancellationToken ct) =>
        new Data(await ManagedBatches().AsNoTracking()
            .OrderByDescending(x => x.GraduationYear).ThenByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id, x.Name, x.GraduationYear, x.AcademicTermId, x.CollegeId,
                TermName = x.AcademicTerm!.Name, CollegeName = x.College!.Name,
                x.ProposalDeadline, x.ManuscriptDeadline, x.IsOpen, x.Revision, x.SelectionEnabled, x.SelectionDeadline, x.ProcessManagementEnabled,
                x.QualityManagementEnabled, x.AdvisorWeight, x.ReviewerWeight, x.DefenseWeight,
                StudentCount = x.Projects.Count,
                PendingCount = x.Projects.Count(p => p.ProposalStatus == ThesisProposalStatus.Pending),
                ApprovedCount = x.Projects.Count(p => p.ProposalStatus == ThesisProposalStatus.Approved)
            }).ToListAsync(ct));

    public async Task<ThesisResult> Advisors(Guid id, string? keyword, CancellationToken ct)
    {
        if (!ManagesTheses && !await SelectionBatches().AnyAsync(x => x.Id == id, ct) && !await AccessibleProjects().AnyAsync(x => x.BatchId == id, ct)) return new Missing();
        var collegeId = await (ManagesTheses ? ManagedBatches() : db.GraduationThesisBatches).Where(x => x.Id == id).Select(x => (Guid?)x.CollegeId).SingleOrDefaultAsync(ct);
        if (!collegeId.HasValue) return new Missing();
        var query = EligibleAdvisors(collegeId.Value).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            query = query.Where(x => x.Name.Contains(search) || x.TeacherNumber.Contains(search));
        }
        return new Data(await query.OrderBy(x => x.TeacherNumber).Take(50)
            .Select(x => new { x.Id, x.Name, x.TeacherNumber }).ToListAsync(ct));
    }

    public async Task<ThesisResult> BatchProjects(Guid id, string? keyword,
        ThesisProposalStatus? status, int page = 1, CancellationToken ct = default,
        ThesisProgress? progress = null, ThesisArchiveStatus? archiveStatus = null)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return new Missing();
        return await ListProjects(db.GraduationThesisProjects.Where(x => x.BatchId == id), keyword, status, page, ct, progress, archiveStatus);
    }

    public Task<ThesisResult> MyProjects(int page = 1, CancellationToken ct = default) =>
        ListProjects(StudentProjects(), null, null, page, ct);

    public Task<ThesisResult> Advisees(string? keyword, ThesisProposalStatus? status,
        int page = 1, CancellationToken ct = default, ThesisProgress? progress = null) =>
        ListProjects(AdvisorProjects(), keyword, status, page, ct, progress);

    public async Task<ThesisResult> Project(Guid id, CancellationToken ct)
    {
        var project = await AccessibleProjects().AsNoTracking().Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.BatchId, BatchName = x.Batch!.Name, x.GraduationYear, x.Batch.IsOpen,
                ProposalDeadline = x.ProposalDeadlineOverride ?? x.Batch.ProposalDeadline,
                x.Student!.StudentNumber, StudentName = x.Student.Name,
                x.Title, x.AdvisorId, AdvisorName = x.Advisor != null ? x.Advisor.Name : null,
                x.Revision, x.ProposalStatus,
                Submissions = x.Submissions.OrderByDescending(s => s.Version).Select(s => new
                {
                    s.Id, s.Version, s.Title, s.Note, s.Status, s.CreatedAt, s.ReviewedAt, s.ReviewNote
                }).ToList()
            }).SingleOrDefaultAsync(ct);
        if (project is null) return new Missing();

        var submissionIds = project.Submissions.Select(x => x.Id).ToArray();
        var files = await db.ApprovalAttachments.AsNoTracking()
            .Where(x => x.ApprovalType == AttachmentType && submissionIds.Contains(x.ApprovalId))
            .OrderBy(x => x.CreatedAt)
            .Select(x => new { x.ApprovalId, x.Id, x.FileName, x.Length }).ToListAsync(ct);
        var maySubmit = UserScope.IsInRole(SystemRoles.Student) && await StudentProjects().AnyAsync(x => x.Id == id &&
            !x.Student!.IsArchived && x.Student.Status == StudentStatus.Active, ct);
        var mayReview = UserScope.IsInRole(SystemRoles.Teacher) && await AdvisorProjects().AnyAsync(x => x.Id == id && !x.Advisor!.IsArchived &&
            x.Advisor.Status == TeacherStatus.Active, ct);
        var deadlinePassed = project.ProposalDeadline < SchoolToday;
        var taskReady = await ProcessGate(id, ThesisProcessKind.TaskBook, ct);
        return new Data(new
        {
            project.Id, project.BatchId, project.BatchName, project.GraduationYear, project.IsOpen,
            project.ProposalDeadline, project.StudentNumber, project.StudentName, project.Title, project.AdvisorId,
            project.AdvisorName, project.Revision, project.ProposalStatus,
            DeadlinePassed = deadlinePassed,
            TaskReady = taskReady,
            CanSubmit = maySubmit && project.AdvisorId.HasValue && !deadlinePassed && taskReady &&
                project.ProposalStatus is ThesisProposalStatus.NotSubmitted or ThesisProposalStatus.Returned,
            CanReview = mayReview && project.ProposalStatus == ThesisProposalStatus.Pending,
            Submissions = project.Submissions.Select(x => new
            {
                x.Id, x.Version, x.Title, x.Note, x.Status, x.CreatedAt, x.ReviewedAt, x.ReviewNote,
                Files = files.Where(f => f.ApprovalId == x.Id).Select(f => new { f.Id, f.FileName, f.Length })
            })
        });
    }

    private async Task<ThesisResult> ListProjects(IQueryable<GraduationThesisProject> projects, string? keyword,
        ThesisProposalStatus? status, int page, CancellationToken ct, ThesisProgress? progress = null, ThesisArchiveStatus? archiveStatus = null)
    {
        const int pageSize = 20;
        projects = projects.AsNoTracking();
        if (status.HasValue) projects = projects.Where(x => x.ProposalStatus == status.Value);
        if (progress.HasValue) projects = projects.Where(x => x.ProposalStatus == ThesisProposalStatus.Approved && x.Progress == progress.Value);
        if (archiveStatus.HasValue)
            projects = projects.Where(x => db.ThesisFinalSubmissions.Where(f => f.ProjectId == x.Id)
                .OrderByDescending(f => f.Version).Select(f => (ThesisArchiveStatus?)f.Status).FirstOrDefault() == archiveStatus.Value);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            projects = projects.Where(x => x.Student!.Name.Contains(search) ||
                x.Student.StudentNumber.Contains(search) || (x.Title != null && x.Title.Contains(search)));
        }
        var total = await projects.CountAsync(ct);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
        var items = await projects.OrderByDescending(x => x.GraduationYear).ThenBy(x => x.Student!.StudentNumber)
            .ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id, x.BatchId, BatchName = x.Batch!.Name, x.GraduationYear,
                x.Student!.StudentNumber, StudentName = x.Student.Name,
                x.Title, x.AdvisorId, AdvisorName = x.Advisor != null ? x.Advisor.Name : null,
                x.ProposalStatus, x.Progress, x.Revision,
                ArchiveStatus = db.ThesisFinalSubmissions.Where(f => f.ProjectId == x.Id)
                    .OrderByDescending(f => f.Version).Select(f => (ThesisArchiveStatus?)f.Status).FirstOrDefault()
            }).ToListAsync(ct);
        return new Data(new { items, page, pageSize, total });
    }

    public Task<ThesisResult> ReviewTasks(string? keyword, int page = 1, CancellationToken ct = default,
        ThesisProgress? progress = null) =>
        ListProjects(ReviewProjects(pendingOnly: progress == ThesisProgress.ReviewerReview), keyword, null, page, ct, progress);

    public Task<ThesisResult> DefenseTasks(string? keyword, int page = 1, CancellationToken ct = default,
        ThesisProgress? progress = null) =>
        ListProjects(DefenseProjects(pendingOnly: progress == ThesisProgress.DefenseScheduled), keyword, null, page, ct, progress);
}
