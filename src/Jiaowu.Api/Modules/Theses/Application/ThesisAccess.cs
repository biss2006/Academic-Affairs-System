using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Domain.ThesisRules;

namespace Jiaowu.Api.Modules.Theses.Application;

internal abstract class ThesisAccess(AppDbContext context, ICurrentUserDataScope current)
{
    protected AppDbContext db { get; } = context;

    internal const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;

    internal const string Participants = Managers + "," + SystemRoles.Student + "," + SystemRoles.Teacher;

    protected const string AttachmentType = "ThesisProposal";

    protected const string ManuscriptAttachmentType = "ThesisManuscript";

    protected const string FinalAttachmentType = "ThesisFinal";

    protected static readonly TimeZoneInfo SchoolTimeZone = TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");

    protected CurrentUserScope UserScope => current.Current;

    protected bool ManagesTheses => Managers.Split(',').Any(UserScope.IsInRole);

    protected static DateOnly SchoolToday => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SchoolTimeZone));

    protected IQueryable<GraduationThesisBatch> ManagedBatches()
    {
        var college = UserScope.RestrictedCollegeId;
        return db.GraduationThesisBatches.Where(x => !college.HasValue || x.CollegeId == college.Value);
    }

    protected IQueryable<GraduationThesisProject> ManagedProjects() =>
        db.GraduationThesisProjects.Where(x => ManagedBatches().Any(b => b.Id == x.BatchId));

    protected IQueryable<GraduationThesisProject> StudentProjects()
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen && x.Student!.UserId == userId);
    }

    protected IQueryable<GraduationThesisProject> AdvisorProjects()
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen && x.Advisor != null && x.Advisor.UserId == userId);
    }

    protected IQueryable<GraduationThesisProject> AccessibleProjects()
    {
        var user = UserScope;
        var manages = ManagesTheses;
        var college = user.RestrictedCollegeId;
        var student = user.IsInRole(SystemRoles.Student);
        var teacher = user.IsInRole(SystemRoles.Teacher);
        var userId = user.UserId;
        return db.GraduationThesisProjects.Where(x =>
            (manages && (!college.HasValue || x.Batch!.CollegeId == college.Value)) ||
            (x.Batch!.IsOpen && ((student && x.Student!.UserId == userId) ||
                (teacher && x.Advisor != null && x.Advisor.UserId == userId))));
    }

    protected IQueryable<Teacher> EligibleAdvisors(Guid collegeId) =>
        db.Teachers.Where(x => x.CollegeId == collegeId && x.Status == TeacherStatus.Active && !x.IsArchived &&
            db.Users.Any(u => u.Id == x.UserId && u.IsEnabled) &&
            db.UserRoles.Any(ur => ur.UserId == x.UserId &&
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == SystemRoles.Teacher)));

    protected IQueryable<GraduationThesisBatch> SelectionBatches()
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

    protected IQueryable<GraduationThesisProject> ReviewProjects(bool pendingOnly = false)
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen &&
            UserScope.IsInRole(SystemRoles.Teacher) && x.Manuscripts.Any(m => m.Reviewer!.UserId == userId &&
                (!pendingOnly || !m.ReviewedAt.HasValue && !x.Manuscripts.Any(newer => newer.Version > m.Version))));
    }

    protected IQueryable<GraduationThesisProject> DefenseProjects(bool pendingOnly = false)
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen &&
            UserScope.IsInRole(SystemRoles.Teacher) && x.DefenseRounds.Any(r =>
                (!pendingOnly || r.Decision == null) &&
                (r.Panel!.Chair!.UserId == userId || r.Panel.Members.Any(m => m.Teacher!.UserId == userId))));
    }

    protected async Task<bool> ProcessGate(Guid id, ThesisProcessKind kind, CancellationToken ct)
    {
        if (!await db.GraduationThesisProjects.AnyAsync(x => x.Id == id && x.Batch!.ProcessManagementEnabled, ct)) return true;
        return await HasApprovedProcessRecord(id, kind, ct);
    }

    protected async Task<bool> HasApprovedProcessRecord(Guid id, ThesisProcessKind kind, CancellationToken ct)
    {
        return await db.ThesisProcessRecords.Where(x => x.ProjectId == id && x.Kind == kind && !x.IsSuperseded &&
            x.AssignmentTitle == x.Project!.Title && x.AssignmentAdvisorId == x.Project.AdvisorId)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => (ThesisProcessStatus?)x.Status).FirstOrDefaultAsync(ct) == ThesisProcessStatus.Approved;
    }

    protected Task<ThesisManuscript?> LatestManuscript(Guid projectId, CancellationToken ct) =>
        db.ThesisManuscripts.Where(x => x.ProjectId == projectId).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);

    protected Task<ThesisFinalSubmission?> LatestFinal(Guid id, CancellationToken ct) =>
        db.ThesisFinalSubmissions.Where(x => x.ProjectId == id).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);

    protected static ApprovalAttachmentPolicy ManuscriptFilePolicy(string type = ManuscriptAttachmentType) => new()
    {
        ApprovalType = type, AllowedExtensions = ".pdf", MaxFileCount = 1, MaxFileBytes = 50 * 1024 * 1024
    };

    protected async Task<bool> CanArchive(GraduationThesisProject project, CancellationToken ct) =>
        project.Progress == ThesisProgress.Published && project.ResultPublishedAt.HasValue &&
        FinalDecision(await db.ThesisDefenseRounds.Where(x => x.ProjectId == project.Id).OrderByDescending(x => x.Round)
            .Select(x => x.Decision).FirstOrDefaultAsync(ct)) == ThesisDefenseDecision.Passed;

    protected sealed record ArchiveCheck(string Key, bool Complete, bool Required);

    protected async Task<List<ArchiveCheck>> ArchiveChecklist(GraduationThesisProject project, ThesisFinalSubmission? final, CancellationToken ct)
    {
        var proposal = await db.ThesisProposalSubmissions.Where(x => x.ProjectId == project.Id && x.Status == ThesisProposalStatus.Approved)
            .OrderByDescending(x => x.Version).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        var round = await db.ThesisDefenseRounds.AsNoTracking().Where(x => x.ProjectId == project.Id).OrderByDescending(x => x.Round).FirstOrDefaultAsync(ct);
        var manuscript = round is null ? null : await db.ThesisManuscripts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == round.ManuscriptId, ct);
        var process = project.Batch!.ProcessManagementEnabled;
        return [
            new("TaskBook", await HasApprovedProcessRecord(project.Id, ThesisProcessKind.TaskBook, ct), process),
            new("Proposal", proposal.HasValue && await db.ApprovalAttachments.AnyAsync(x => x.ApprovalType == AttachmentType && x.ApprovalId == proposal, ct), true),
            new("Guidance", await db.ThesisProcessRecords.AnyAsync(x => x.ProjectId == project.Id && x.Kind == ThesisProcessKind.Guidance && !x.IsSuperseded, ct), false),
            new("Midterm", await HasApprovedProcessRecord(project.Id, ThesisProcessKind.Midterm, ct), process),
            new("Manuscript", manuscript?.AdvisorApproved == true && manuscript.AdmittedToDefense == true && await db.ApprovalAttachments.AnyAsync(x => x.ApprovalType == ManuscriptAttachmentType && x.ApprovalId == manuscript.Id, ct), true),
            new("Defense", project.ResultPublishedAt.HasValue && round?.Score.HasValue == true && FinalDecision(round.Decision) == ThesisDefenseDecision.Passed, true),
            new("Final", final is not null && await db.ApprovalAttachments.AnyAsync(x => x.ApprovalType == FinalAttachmentType && x.ApprovalId == final.Id, ct), true),
            new("AdvisorConfirmation", final?.AdvisorApproved == true, project.Batch.QualityManagementEnabled)
        ];
    }
}
