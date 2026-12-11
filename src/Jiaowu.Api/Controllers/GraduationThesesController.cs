using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Net.Mime;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = Participants)]
[Route("api/graduation-theses")]
public sealed partial class GraduationThesesController(
    AppDbContext db,
    ICurrentUserDataScope scope,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ILogger<GraduationThesesController> logger) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;
    private const string Participants = Managers + "," + SystemRoles.Student + "," + SystemRoles.Teacher;
    private const string AttachmentType = "ThesisProposal";
    private static readonly TimeZoneInfo SchoolTimeZone = TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");

    private CurrentUserScope UserScope => scope.Current;
    private bool ManagesTheses => Managers.Split(',').Any(UserScope.IsInRole);
    private static DateOnly SchoolToday => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SchoolTimeZone));

    [HttpGet("batches")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Batches(CancellationToken ct) =>
        Ok(await ManagedBatches().AsNoTracking()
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

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> CreateBatch(ThesisBatchCreate request, CancellationToken ct)
    {
        if (!UserScope.CanAccessCollege(request.CollegeId)) return Forbid();
        if (request.QualityManagementEnabled && !ValidWeights(request.AdvisorWeight, request.ReviewerWeight, request.DefenseWeight))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.InvalidWeights"));
        if (!await db.Colleges.AnyAsync(x => x.Id == request.CollegeId && x.IsEnabled, ct) ||
            !await db.AcademicTerms.AnyAsync(x => x.Id == request.AcademicTermId && x.IsEnabled && !x.IsArchived, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.CollegeTermRequired"));
        if (request.ProposalDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlineBeforeToday"));
        if (request.SelectionEnabled && (request.SelectionDeadline is null || request.SelectionDeadline < SchoolToday || request.SelectionDeadline > request.ProposalDeadline))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlineRange"));
        if (request.ManuscriptDeadline < request.ProposalDeadline) return Error(SharedResourceText.Get("GraduationTheses.Messages.ManuscriptBeforeProposal"));
        if (await db.GraduationThesisBatches.AnyAsync(x => x.CollegeId == request.CollegeId &&
            x.GraduationYear == request.GraduationYear && x.AcademicTermId == request.AcademicTermId, ct))
            return Conflict(new { message = SharedResourceText.Get("GraduationTheses.Messages.CollegeBatchExists") });

        var batch = new GraduationThesisBatch
        {
            Name = request.Name.Trim(), GraduationYear = request.GraduationYear,
            AcademicTermId = request.AcademicTermId, CollegeId = request.CollegeId,
            ProposalDeadline = request.ProposalDeadline, ManuscriptDeadline = request.ManuscriptDeadline,
            SelectionEnabled = request.SelectionEnabled, SelectionDeadline = request.SelectionDeadline, ProcessManagementEnabled = request.ProcessManagementEnabled,
            QualityManagementEnabled = request.QualityManagementEnabled, AdvisorWeight = request.AdvisorWeight,
            ReviewerWeight = request.ReviewerWeight, DefenseWeight = request.DefenseWeight
        };
        db.GraduationThesisBatches.Add(batch);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return Conflict(new { message = SharedResourceText.Get("GraduationTheses.Messages.CollegeBatchExists") });
        }
        return Ok(new { batch.Id });
    }

    [HttpPut("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> UpdateBatch(Guid id, ThesisBatchUpdate request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (batch.Revision != request.Revision) return Stale();
        if (request.ProposalDeadline != batch.ProposalDeadline && request.ProposalDeadline < SchoolToday)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlineBeforeToday"));
        var manuscriptDeadline = request.ClearManuscriptDeadline ? null : request.ManuscriptDeadline ?? batch.ManuscriptDeadline;
        if (batch.SelectionEnabled && (request.SelectionDeadline is null || request.SelectionDeadline > request.ProposalDeadline))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionBeforeProposal"));
        if (batch.SelectionEnabled) batch.SelectionDeadline = request.SelectionDeadline;
        if (manuscriptDeadline < request.ProposalDeadline)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ManuscriptBeforeProposal"));
        batch.Name = request.Name.Trim();
        batch.ProposalDeadline = request.ProposalDeadline;
        batch.ManuscriptDeadline = manuscriptDeadline;
        batch.Revision = Guid.NewGuid();
        return await Save(ct);
    }

    [HttpPost("batches/{id:guid}/open")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> OpenBatch(Guid id, ThesisRevision request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (batch.IsOpen) return NoContent();
        if (batch.Revision != request.Revision) return Stale();
        if (batch.ProposalDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlineUpdateRequired"));
        if (!await db.GraduationThesisProjects.AnyAsync(x => x.BatchId == id && x.AdvisorId != null, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.StudentsAndAssignmentsRequired"));
        batch.IsOpen = true;
        batch.Revision = Guid.NewGuid();
        return await Save(ct);
    }

    [HttpDelete("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> DeleteBatch(Guid id, [FromQuery] Guid revision, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();
        if (batch.Revision != revision) return Stale();
        if (batch.IsOpen || await db.GraduationThesisProjects.AnyAsync(x => x.BatchId == id, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.BatchDeleteNotEmpty"));
        if (await db.ThesisTopics.AnyAsync(x => x.BatchId == id, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.BatchHasTopics"));

        db.GraduationThesisBatches.Remove(batch);
        return await Save(ct);
    }

    [HttpPost("batches/{id:guid}/students")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> ImportStudents(Guid id, ThesisStudentImport request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return NotFound();

        var numbers = request.StudentNumbers.Select(x => x?.Trim() ?? "").ToArray();
        var lookupNumbers = numbers.Where(x => x.Length is > 0 and <= 64)
            .Select(x => x.ToUpperInvariant()).Distinct().ToArray();
        var students = await db.Students.AsNoTracking()
            .Where(x => x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId &&
                lookupNumbers.Contains(x.StudentNumber.ToUpper()))
            .Select(x => new { x.Id, x.StudentNumber, x.Status, x.IsArchived, x.EnrollmentYear })
            .ToListAsync(ct);
        var roster = students.ToLookup(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase);
        var ids = students.Select(x => x.Id).ToArray();
        var existing = await db.GraduationThesisProjects.AsNoTracking()
            .Where(x => x.GraduationYear == batch.GraduationYear && ids.Contains(x.StudentId))
            .ToDictionaryAsync(x => x.StudentId, x => x.BatchId, ct);

        var rows = new List<ThesisImportRow>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var number in numbers)
        {
            var matches = roster[number];
            var student = matches.FirstOrDefault();
            string status;
            if (number.Length is 0 or > 64) status = "InvalidNumber";
            else if (!seen.Add(number)) status = "DuplicateInput";
            else if (student is null) status = "NotFound";
            else if (matches.Skip(1).Any()) status = "Ambiguous";
            else if (student.IsArchived || student.Status != StudentStatus.Active || student.EnrollmentYear > batch.GraduationYear)
                status = "Ineligible";
            else if (existing.TryGetValue(student.Id, out var existingBatch))
                status = existingBatch == id ? "AlreadyImported" : "OtherBatch";
            else
            {
                db.GraduationThesisProjects.Add(new GraduationThesisProject
                {
                    BatchId = id, GraduationYear = batch.GraduationYear, StudentId = student.Id
                });
                status = "Imported";
            }
            rows.Add(new ThesisImportRow(number, status));
        }

        if (rows.Any(x => x.Status == "Imported"))
        {
            // The batch revision also guards imports against a simultaneous deletion.
            batch.Revision = Guid.NewGuid();
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Stale();
            }
            catch (DbUpdateException ex) when (IsDuplicateKey(ex) || IsForeignKeyViolation(ex))
            {
                return Stale();
            }
        }
        return Ok(rows);
    }

    [HttpGet("batches/{id:guid}/advisors")]
    public async Task<IActionResult> Advisors(Guid id, [FromQuery] string? keyword, CancellationToken ct)
    {
        if (!ManagesTheses && !await SelectionBatches().AnyAsync(x => x.Id == id, ct) && !await AccessibleProjects().AnyAsync(x => x.BatchId == id, ct)) return NotFound();
        var collegeId = await (ManagesTheses ? ManagedBatches() : db.GraduationThesisBatches).Where(x => x.Id == id).Select(x => (Guid?)x.CollegeId).SingleOrDefaultAsync(ct);
        if (!collegeId.HasValue) return NotFound();
        var query = EligibleAdvisors(collegeId.Value).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            query = query.Where(x => x.Name.Contains(search) || x.TeacherNumber.Contains(search));
        }
        return Ok(await query.OrderBy(x => x.TeacherNumber).Take(50)
            .Select(x => new { x.Id, x.Name, x.TeacherNumber }).ToListAsync(ct));
    }

    [HttpGet("batches/{id:guid}/projects")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> BatchProjects(Guid id, [FromQuery] string? keyword,
        [FromQuery] ThesisProposalStatus? status, [FromQuery] int page = 1, CancellationToken ct = default,
        [FromQuery] ThesisProgress? progress = null, [FromQuery] ThesisArchiveStatus? archiveStatus = null)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return NotFound();
        return await ListProjects(db.GraduationThesisProjects.Where(x => x.BatchId == id), keyword, status, page, ct, progress, archiveStatus);
    }

    [HttpGet("my-projects")]
    [Authorize(Roles = SystemRoles.Student)]
    public Task<IActionResult> MyProjects([FromQuery] int page = 1, CancellationToken ct = default) =>
        ListProjects(StudentProjects(), null, null, page, ct);

    [HttpGet("advisees")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> Advisees([FromQuery] string? keyword, [FromQuery] ThesisProposalStatus? status,
        [FromQuery] int page = 1, CancellationToken ct = default, [FromQuery] ThesisProgress? progress = null) =>
        ListProjects(AdvisorProjects(), keyword, status, page, ct, progress);

    [HttpGet("projects/{id:guid}")]
    public async Task<IActionResult> Project(Guid id, CancellationToken ct)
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
        if (project is null) return NotFound();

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
        return Ok(new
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

    [HttpPut("projects/{id:guid}/assignment")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Assign(Guid id, ThesisAssignment request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision) return Stale();
        if (project.ProposalStatus is ThesisProposalStatus.Pending or ThesisProposalStatus.Approved)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalPreventsAssignmentEdit"));
        if (!await EligibleAdvisors(project.Batch!.CollegeId).AnyAsync(x => x.Id == request.AdvisorId, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ActiveAdvisorRequired"));

        var title = request.Title.Trim();
        var reason = request.ChangeReason?.Trim();
        if (project.Title == title && project.AdvisorId == request.AdvisorId) return NoContent();
        if (project.Title is not null && string.IsNullOrWhiteSpace(reason))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.AssignmentChangeReasonRequired"));
        if (project.Student!.UserId is { } studentUserId &&
            await db.Teachers.AnyAsync(x => x.Id == request.AdvisorId && x.UserId == studentUserId, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelfAdvisingNotAllowed"));

        db.ThesisAssignmentChanges.Add(new ThesisAssignmentChange
        {
            ProjectId = id, PreviousTitle = project.Title, PreviousAdvisorId = project.AdvisorId,
            Title = title, AdvisorId = request.AdvisorId, ChangedByUserId = UserScope.UserId, Reason = reason
        });
        project.Title = title;
        project.AdvisorId = request.AdvisorId;
        await SupersedeProcessRecords(id, ct);
        var selections = await db.ThesisSelectionApplications.Include(x => x.Topic).Where(x => x.ProjectId == id &&
            (x.Status == ThesisSelectionStatus.Pending || x.Status == ThesisSelectionStatus.Accepted || x.Status == ThesisSelectionStatus.Confirmed)).ToListAsync(ct);
        foreach (var selection in selections)
        {
            selection.Status = ThesisSelectionStatus.Withdrawn;
            selection.CollegeNote = reason ?? SharedResourceText.GetDefault("GraduationTheses.Messages.CollegeAssignment");
            selection.Revision = Guid.NewGuid();
            if (selection.Topic is not null) selection.Topic.Revision = Guid.NewGuid();
        }
        project.Revision = Guid.NewGuid();
        if (!project.Batch.IsOpen)
            project.Batch.Revision = Guid.NewGuid();
        return await Save(ct);
    }

    [HttpDelete("projects/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> RemoveStudent(Guid id, [FromQuery] Guid revision, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != revision) return Stale();
        if (project.ProposalStatus != ThesisProposalStatus.NotSubmitted)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProjectHasProposal"));
        if (await db.ThesisSelectionApplications.AnyAsync(x => x.ProjectId == id, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProjectHasSelection"));
        if (await db.ThesisProcessRecords.AnyAsync(x => x.ProjectId == id, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProjectHasProcess"));

        project.Batch!.Revision = Guid.NewGuid();
        db.GraduationThesisProjects.Remove(project);
        return await Save(ct);
    }

    [HttpGet("proposal-policy")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> ProposalPolicy(CancellationToken ct)
    {
        var policy = await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == AttachmentType, ct)
            ?? ApprovalAttachmentPoliciesController.Default(AttachmentType);
        return Ok(new { policy.AllowedExtensions, policy.MaxFileBytes, policy.MaxFileCount });
    }

    [HttpPost("projects/{id:guid}/proposals")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public async Task<IActionResult> Submit(Guid id, [FromForm] ThesisProposalCreate request, CancellationToken ct)
    {
        var project = await StudentProjects().Include(x => x.Batch).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision) return Stale();
        if (project.Student!.IsArchived || project.Student.Status != StudentStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalStudentIneligible"));
        if (project.ProposalStatus is not (ThesisProposalStatus.NotSubmitted or ThesisProposalStatus.Returned) ||
            project.AdvisorId is not { } advisorId || project.Title is null)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalStageInvalid"));
        if ((project.ProposalDeadlineOverride ?? project.Batch!.ProposalDeadline) < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlinePassed"));
        if (!await ProcessGate(id, ThesisProcessKind.TaskBook, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.TaskBookRequired"));
        var advisorUserId = await EligibleAdvisors(project.Batch!.CollegeId).Where(x => x.Id == advisorId)
            .Select(x => x.UserId).SingleOrDefaultAsync(ct);
        if (advisorUserId is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.AdvisorAccountUnavailable"));
        if (advisorUserId == UserScope.UserId) return Error(SharedResourceText.Get("GraduationTheses.Messages.SelfAdvisingNotAllowed"));
        if (request.Files.Count == 0) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalFilesRequired"));

        var version = await db.ThesisProposalSubmissions.Where(x => x.ProjectId == id)
            .MaxAsync(x => (int?)x.Version, ct) ?? 0;
        var submission = new ThesisProposalSubmission
        {
            ProjectId = id, Version = version + 1, Title = project.Title,
            AdvisorId = advisorId, Note = request.Note?.Trim()
        };
        await using var attachments = new PreparedApprovalAttachments(configuration, environment, logger);
        var attachmentError = await attachments.PrepareAsync(db, AttachmentType, submission.Id, UserScope.UserId, request.Files, ct);
        if (attachmentError is not null) return Error(attachmentError);

        project.ProposalStatus = ThesisProposalStatus.Pending;
        project.Revision = Guid.NewGuid();
        db.ThesisProposalSubmissions.Add(submission);
        attachments.MarkSaveStarted();
        try
        {
            await NotificationService.SendAsync(db, advisorUserId.Value, NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalPending"),
                NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalPendingDetail", project.Student.Name, submission.Title),
                $"/graduation-theses?tab=advisor&project={id}", ct, NotificationCategory.Approval);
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
        return Ok(new { submission.Id });
    }

    [HttpPost("projects/{id:guid}/proposals/{submissionId:guid}/review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> Review(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await AdvisorProjects().Include(x => x.Advisor).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Advisor!.IsArchived || project.Advisor.Status != TeacherStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.AdvisorCannotReviewProposal"));
        if (project.Student!.UserId == UserScope.UserId) return Forbid();
        if (project.Revision != request.Revision || project.ProposalStatus != ThesisProposalStatus.Pending)
            return Stale();
        var submission = await db.ThesisProposalSubmissions.SingleOrDefaultAsync(x => x.Id == submissionId &&
            x.ProjectId == id && x.Status == ThesisProposalStatus.Pending, ct);
        if (submission is null) return NotFound();
        if (request.Approved is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.ApproveOrReturnRequired"));
        if (request.Approved == false && string.IsNullOrWhiteSpace(request.Note)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalReturnCommentsRequired"));

        submission.Status = request.Approved.Value ? ThesisProposalStatus.Approved : ThesisProposalStatus.Returned;
        submission.ReviewNote = request.Note?.Trim();
        submission.ReviewedAt = DateTime.UtcNow;
        submission.ReviewedByUserId = UserScope.UserId;
        project.ProposalStatus = submission.Status;
        project.Revision = Guid.NewGuid();
        try
        {
            if (project.Student.UserId is { } userId)
                await NotificationService.SendAsync(db, userId,
                    request.Approved.Value ? NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalApproved") : NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalReturned"),
                    NotificationText.Resource("Notifications.Templates.GraduationTheses.ProposalReviewUpdated", submission.Title),
                    $"/graduation-theses?tab=student&project={id}", ct, NotificationCategory.Approval);
            else
                await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        return NoContent();
    }

    [HttpGet("projects/{id:guid}/proposals/{submissionId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid submissionId, Guid attachmentId, CancellationToken ct)
    {
        if (!await AccessibleProjects().AnyAsync(x => x.Id == id && x.Submissions.Any(s => s.Id == submissionId), ct))
            return NotFound();
        var file = await db.ApprovalAttachments.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == attachmentId && x.ApprovalType == AttachmentType && x.ApprovalId == submissionId, ct);
        if (file is null) return NotFound();
        Response.ContentType = MediaTypeNames.Application.Octet;
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.ContentLength = file.Length;
        await new ApprovalAttachmentStorage(configuration, environment).CopyToAsync(file.StorageProvider, file.StorageKey, Response.Body, ct);
        return new EmptyResult();
    }

    private IQueryable<GraduationThesisBatch> ManagedBatches()
    {
        var college = UserScope.RestrictedCollegeId;
        return db.GraduationThesisBatches.Where(x => !college.HasValue || x.CollegeId == college.Value);
    }

    private IQueryable<GraduationThesisProject> ManagedProjects() =>
        db.GraduationThesisProjects.Where(x => ManagedBatches().Any(b => b.Id == x.BatchId));

    private IQueryable<GraduationThesisProject> StudentProjects()
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen && x.Student!.UserId == userId);
    }

    private IQueryable<GraduationThesisProject> AdvisorProjects()
    {
        var userId = UserScope.UserId;
        return db.GraduationThesisProjects.Where(x => x.Batch!.IsOpen && x.Advisor != null && x.Advisor.UserId == userId);
    }

    private IQueryable<GraduationThesisProject> AccessibleProjects()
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

    private IQueryable<Teacher> EligibleAdvisors(Guid collegeId) =>
        db.Teachers.Where(x => x.CollegeId == collegeId && x.Status == TeacherStatus.Active && !x.IsArchived &&
            db.Users.Any(u => u.Id == x.UserId && u.IsEnabled) &&
            db.UserRoles.Any(ur => ur.UserId == x.UserId &&
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == SystemRoles.Teacher)));

    private async Task<IActionResult> ListProjects(IQueryable<GraduationThesisProject> projects, string? keyword,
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
        return Ok(new { items, page, pageSize, total });
    }

    private async Task<IActionResult> Save(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return NoContent();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        catch (DbUpdateException ex) when (IsForeignKeyViolation(ex))
        {
            return Stale();
        }
    }

    private static bool IsDuplicateKey(DbUpdateException ex) =>
        ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 } or
            Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 2067 };

    private static bool IsForeignKeyViolation(DbUpdateException ex) =>
        ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1451 or 1452 } or
            Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 787 or 1811 };

    private BadRequestObjectResult Error(string message) => BadRequest(new { message });
    private ConflictObjectResult Stale() => Conflict(new { message = SharedResourceText.Get("GraduationTheses.Messages.RecordChanged") });
}

public sealed record ThesisBatchCreate([Required, MaxLength(120)] string Name, [Range(2000, 2200)] int GraduationYear,
    Guid CollegeId, Guid AcademicTermId, DateOnly ProposalDeadline, DateOnly? ManuscriptDeadline = null,
    bool SelectionEnabled = false, DateOnly? SelectionDeadline = null, bool ProcessManagementEnabled = false,
    bool QualityManagementEnabled = false, int AdvisorWeight = 0, int ReviewerWeight = 0, int DefenseWeight = 0);
public sealed record ThesisBatchUpdate([Required, MaxLength(120)] string Name, DateOnly ProposalDeadline, Guid Revision,
    DateOnly? ManuscriptDeadline = null, bool ClearManuscriptDeadline = false, DateOnly? SelectionDeadline = null);
public sealed record ThesisRevision(Guid Revision);
public sealed record ThesisStudentImport([Required, MinLength(1), MaxLength(300)] string[] StudentNumbers);
public sealed record ThesisImportRow(string StudentNumber, string Status);
public sealed record ThesisAssignment([Required, MaxLength(200)] string Title, Guid AdvisorId, Guid Revision,
    [MaxLength(500)] string? ChangeReason);
public sealed record ThesisProposalReview(bool? Approved, [MaxLength(1000)] string? Note, Guid Revision, [Range(0, 100)] decimal? Score = null);

public sealed class ThesisProposalCreate
{
    public Guid Revision { get; init; }
    [MaxLength(1000)] public string? Note { get; init; }
    public List<IFormFile> Files { get; init; } = [];
}
