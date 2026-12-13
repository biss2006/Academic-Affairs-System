using Jiaowu.Api.Modules.Grades.Application;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Jiaowu.Api.Modules.Approvals.Application;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Approvals;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/approvals")]
public sealed partial class ApprovalsController(
    AppDbContext db,
    ICurrentUserDataScope scope,
    StudentAcademicStatisticsService? studentAcademicStatistics = null,
    IStringLocalizer<SharedResource>? localizer = null,
    BrandingOptions? brandingOptions = null) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;
    private const string Teachers = Managers + "," + SystemRoles.Teacher;
    private const string Students = Managers + "," + SystemRoles.Student;
    private CourseApprovalRouting Routing => new(db);
    private CourseApplicationCommand Applications => new(db, scope.Current.UserId);

    private ActionResult ApplicationResponse(ApplicationResult result) => result switch
    {
        ApplicationResult.Created created => Created(string.Empty, new { created.Id }),
        ApplicationResult.StudentMissing => StudentNotFound(),
        ApplicationResult.Conflict conflict => ConflictProblem(conflict.Detail),
        ApplicationResult.InvalidFile error => BadRequest(new { message = error.Detail }),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ApprovalQueryScope QueryScope => new(db, scope.Current);
    private ApprovalProgressQueries ProgressQueries => new(db, QueryScope);
    private ApprovalPendingQueries PendingQueries => new(db, QueryScope);
    private CourseReviewCommand CourseReview => new(db, scope.Current);

    private GradeModificationCommand GradeChanges => new(db, QueryScope, new GradeCorrectionPolicy(), studentAcademicStatistics);

    private ActionResult GradeResponse(GradeChangeResult result) => result switch
    {
        GradeChangeResult.Created created => Created("", new { created.Id }),
        GradeChangeResult.Saved => NoContent(),
        GradeChangeResult.Missing => NotFound(),
        GradeChangeResult.Conflict conflict => ConflictProblem(conflict.Detail),
        GradeChangeResult.Invalid invalid => ValidationProblem(invalid.Detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ActionResult ReviewResponse(CourseReviewResult result) => result switch
    {
        CourseReviewResult.Saved => NoContent(),
        CourseReviewResult.Missing => NotFound(),
        CourseReviewResult.Forbidden => Forbid(),
        CourseReviewResult.Processed => ConflictProblem(SharedResourceText.Get("Approvals.Request.AlreadyProcessed")),
        CourseReviewResult.PublishedGrade => ConflictProblem(SharedResourceText.Get("Approvals.Course.PublishedGrade")),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    [HttpGet("workflow-settings")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetWorkflowSettings(CancellationToken ct) =>
        Ok(await Routing.SettingsAsync(ct));

    [HttpPut("workflow-settings/{type}")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> UpdateWorkflowSetting(string type, ApprovalRouteSettingRequest request, CancellationToken ct) =>
        await Routing.UpdateAsync(type, request.ReviewerRole, ct)
            ? NoContent()
            : ValidationProblem(SharedResourceText.Get("Approvals.Workflow.TypeOrRoleInvalid"));

    [HttpGet("forms/{type}/{id:guid}.docx")]
    public async Task<IActionResult> DownloadApprovalForm(string type, Guid id, CancellationToken ct)
    {
        var document = await new ApprovalFormQueries(db, ProgressQueries, brandingOptions?.InstitutionName ?? "")
            .GenerateAsync(type, id, ct);
        return document is null ? NotFound() : File(document.Content,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", document.FileName);
    }

    [HttpGet("progress/{type}/{id:guid}")]
    public async Task<ActionResult<ApprovalProgressResponse>> GetProgress(string type, Guid id, CancellationToken ct)
    {
        var progress = await ProgressQueries.GetAsync(type, id, ct);
        return progress is null ? NotFound() : Ok(progress);
    }

    // This list is based on saved reviewer identities, never on the current
    // status alone: a later reviewer may already have advanced the workflow.
    [HttpGet("reviewed")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalReviewedResult>> GetReviewed(int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000)
            return ValidationProblem(SharedResourceText.Get("Approvals.Pagination.Invalid"));

        return Ok(await new ApprovalReviewedQueries(db, QueryScope).GetAsync(page, pageSize, ct));
    }

    [HttpGet("pending")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalPendingResult>> GetPending(
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default,
        bool oldestFirst = false,
        string? type = null,
        int? overdueHours = null)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000)
            return ValidationProblem(SharedResourceText.Get("Approvals.Pagination.Invalid"));
        if (overdueHours is < 1 or > 8760)
            return ValidationProblem(SharedResourceText.Get("Approvals.Settings.WaitDurationRange"));

        return Ok(await PendingQueries.ListAsync(page, pageSize, oldestFirst, type, overdueHours, ct));
    }

    [HttpGet("pending/{type}/{id:guid}")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalItem>> GetPendingItem(
        string type,
        Guid id,
        CancellationToken ct,
        Guid? secondaryId = null)
    {
        var item = await PendingQueries.FindAsync(type, id, secondaryId, ct);
        return item is null ? NotFound() : Ok(item);
    }

    // ═══════════════ Course Exemption ═══════════════
    [HttpGet("exemptions/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyExemptions(CancellationToken ct)
    {
        var studentId = await GetStudentIdAsync(ct);
        if (studentId is null) return StudentNotFound();
        return Ok(await db.CourseExemptions.AsNoTracking()
            .Where(x => x.StudentId == studentId).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, x.Status, x.Reason, x.ReviewComment, x.SubmittedAt, CourseName = x.TeachingTask!.Course!.Name })
            .ToListAsync(ct));
    }

    [HttpPost("exemptions")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("CourseExemption")]
    public Task<ActionResult> ApplyExemption(ExemptionRequest req, CancellationToken ct) => ApplyExemptionCore(req, null, null, ct);

    [HttpPost("exemptions-with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    [ApprovalWindow("CourseExemption")]
    public Task<ActionResult> ApplyExemptionWithAttachments([FromForm] CourseApplicationWithAttachments req,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ApprovalsController> logger, CancellationToken ct) =>
        ApplyExemptionCore(new ExemptionRequest(req.TeachingTaskId, req.Reason), req.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), ct);

    private async Task<ActionResult> ApplyExemptionCore(ExemptionRequest req, IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken ct) =>
        ApplicationResponse(await Applications.ApplyAsync(TaskApplicationKind.Exemption,
            req.TeachingTaskId, req.Reason, files, upload, ct));

    [HttpPost("exemptions/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveExemption(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null) =>
        ReviewResponse(await CourseReview.Exemption(id, true, body?.Comment, ct));

    [HttpPost("exemptions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectExemption(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        ReviewResponse(await CourseReview.Exemption(id, false, body.Comment, ct));

    // ═══════════════ Deferred Exam ═══════════════
    [HttpGet("deferred/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyDeferred(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        return Ok(await db.DeferredExams.AsNoTracking().Where(x => x.StudentId == sid).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, x.Status, x.Reason, x.ReviewComment, x.SubmittedAt, CourseName = x.TeachingTask!.Course!.Name }).ToListAsync(ct));
    }

    [HttpPost("deferred")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("DeferredExam")]
    public Task<ActionResult> ApplyDeferred(ExemptionRequest req, CancellationToken ct) => ApplyDeferredCore(req, null, null, ct);

    [HttpPost("deferred-with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    [ApprovalWindow("DeferredExam")]
    public Task<ActionResult> ApplyDeferredWithAttachments([FromForm] CourseApplicationWithAttachments req,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ApprovalsController> logger, CancellationToken ct) =>
        ApplyDeferredCore(new ExemptionRequest(req.TeachingTaskId, req.Reason), req.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), ct);

    private async Task<ActionResult> ApplyDeferredCore(ExemptionRequest req, IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken ct) =>
        ApplicationResponse(await Applications.ApplyAsync(TaskApplicationKind.Deferred,
            req.TeachingTaskId, req.Reason, files, upload, ct));

    [HttpPost("deferred/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveDeferred(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null) =>
        ReviewResponse(await CourseReview.Deferred(id, true, body?.Comment, ct));

    [HttpPost("deferred/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectDeferred(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        ReviewResponse(await CourseReview.Deferred(id, false, body.Comment, ct));

    // ═══════════════ Grade Modification (3-level) ═══════════════
    [HttpPost("grade-modifications")]
    [Authorize(Roles = Teachers)]
    [ApprovalWindow("GradeModification")]
    public async Task<ActionResult> ApplyGradeMod(GradeModRequest req, CancellationToken ct) =>
        GradeResponse(await GradeChanges.ApplyAsync(req.GradeRecordId, req.RequestedScore, req.RequestedResult, req.Reason, ct));

    [HttpPost("grade-modifications/{id:guid}/college-approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CollegeApproveGradeMod(Guid id, CancellationToken ct) =>
        GradeResponse(await GradeChanges.CollegeApproveAsync(id, ct));

    [HttpPost("grade-modifications/{id:guid}/approve")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> FinalApproveGradeMod(Guid id, CancellationToken ct) =>
        GradeResponse(await GradeChanges.FinalApproveAsync(id, ct));

    [HttpPost("grade-modifications/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectGradeMod(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        GradeResponse(await GradeChanges.RejectAsync(id, body.Comment, ct));

    // ═══════════════ Course Substitution ═══════════════
    [HttpGet("substitutions/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMySubstitutions(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        return Ok(await db.CourseSubstitutions.AsNoTracking()
            .Where(x => x.StudentId == sid)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new StudentCourseSubstitutionRecord(
                x.Id,
                x.Status,
                x.Reason,
                x.ReviewComment,
                x.SubmittedAt,
                x.OriginalCourse!.Code,
                x.OriginalCourse.Name,
                x.SubstituteCourse!.Code,
                x.SubstituteCourse.Name))
            .ToListAsync(ct));
    }

    [HttpPost("substitutions")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("CourseSubstitution")]
    public async Task<ActionResult> ApplySubstitution(SubstitutionRequest req, CancellationToken ct) =>
        ApplicationResponse(await Applications.SubstituteAsync(req.OriginalCourseId, req.SubstituteCourseId, req.Reason, ct));

    [HttpPost("substitutions/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveSubstitution(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null) =>
        ReviewResponse(await CourseReview.Substitution(id, true, body?.Comment, ct));

    [HttpPost("substitutions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectSubstitution(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        ReviewResponse(await CourseReview.Substitution(id, false, body.Comment, ct));

    // ═══════════════ Student course options ═══════════════
    [HttpGet("my-courses")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyEnrolledCourses(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        var courses = await new CourseApplicationQueries(db).AvailableTasks(sid.Value)
            .OrderByDescending(x => x.AcademicTerm!.IsCurrent)
            .ThenByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Select(x => new StudentApprovalCourseOption(
                x.Id,
                x.CourseId,
                x.TaskNumber,
                x.Course!.Code,
                x.Course.Name,
                x.Course.Credits,
                x.AcademicTerm!.Name,
                x.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .ThenBy(item => item.Teacher!.Name)
                    .Select(item => item.Teacher!.Name),
                db.ScheduleEntries.Any(entry =>
                    entry.TeachingTaskId == x.Id &&
                    entry.SchedulePlan!.Status == SchedulePlanStatus.Published),
                x.SchedulingMode))
            .ToListAsync(ct);
        return Ok(courses);
    }

    [HttpGet("my-grades")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyGrades(CancellationToken ct)
    {
        var sid = await GetStudentIdAsync(ct);
        if (sid is null) return StudentNotFound();
        var grades = await db.GradeRecords.AsNoTracking()
            .Where(x => x.StudentId == sid &&
                        (x.PublishedAt != null ||
                         x.GradeSheet!.Status == GradeSheetStatus.Published))
            .OrderByDescending(x => x.PublishedAt ?? x.GradeSheet!.PublishedAt)
            .Select(x => new StudentApprovalGradeOption(
                x.GradeSheet!.TeachingTask!.CourseId,
                x.GradeSheet.TeachingTask.Course!.Code,
                x.GradeSheet.TeachingTask.Course.Name,
                x.GradeSheet.TeachingTask.Course.Credits,
                x.TotalScore,
                x.GradePoint,
                x.ExamStatus,
                x.GradeSheet.TeachingTask.AcademicTerm!.Name,
                x.GradeSheet.TeachingTask.TaskNumber,
                x.PublishedAt ?? x.GradeSheet.PublishedAt))
            .ToListAsync(ct);
        return Ok(grades);
    }

    [HttpGet("grade-records")]
    [Authorize(Roles = Teachers)]
    public async Task<ActionResult> GetGradeRecordsForMod(CancellationToken ct)
    {
        var records = await QueryScope.AssignedGradeRecords.AsNoTracking()
            .Where(x => x.PublishedAt != null || x.GradeSheet!.Status == GradeSheetStatus.Published)
            .Select(x => new { x.Id, StudentName = x.Student!.Name, StudentNumber = x.Student.StudentNumber, CourseName = x.GradeSheet!.TeachingTask!.Course!.Name, x.TotalScore })
            .ToListAsync(ct);
        return Ok(records);
    }

    // ═══════════════ Helpers ═══════════════
    private async Task<Guid?> GetStudentIdAsync(CancellationToken ct) => await db.Students.Where(s => s.UserId == scope.Current.UserId).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
    private ActionResult StudentNotFound() => Conflict(new ProblemDetails { Title = SharedResourceText.Get("Approvals.Messages.StudentNotLinked"), Detail = SharedResourceText.Get("Grades.Errors.TheCurrentAccountIsNotLinkedToAValidStudentRecord"), Status = 409 });

    private ActionResult ConflictProblem(string d) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "Approvals.Errors.Title"),
        Detail = d,
        Status = 409
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);

}

public sealed record ApprovalRouteSettingRequest([Required] string ReviewerRole);
public sealed record StudentApprovalCourseOption(
    Guid TeachingTaskId,
    Guid CourseId,
    string TaskNumber,
    string CourseCode,
    string CourseName,
    decimal Credits,
    string AcademicTermName,
    IEnumerable<string> TeacherNames,
    bool HasPublishedSchedule,
    TeachingTaskSchedulingMode SchedulingMode);
public sealed record StudentApprovalGradeOption(
    Guid CourseId,
    string CourseCode,
    string CourseName,
    decimal Credits,
    decimal? TotalScore,
    decimal? GradePoint,
    GradeExamStatus ExamStatus,
    string AcademicTermName,
    string TaskNumber,
    DateTime? PublishedAt);
public sealed record StudentCourseSubstitutionRecord(
    Guid Id,
    ApprovalStatus Status,
    string Reason,
    string? ReviewComment,
    DateTime SubmittedAt,
    string OriginalCourseCode,
    string OriginalCourseName,
    string SubstituteCourseCode,
    string SubstituteCourseName);
public sealed record ExemptionRequest(Guid TeachingTaskId, [Required, MaxLength(500)] string Reason);
public sealed class CourseApplicationWithAttachments
{
    public Guid TeachingTaskId { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = "";
    public List<IFormFile> Files { get; init; } = [];
}
public sealed record GradeModRequest(
    Guid GradeRecordId,
    decimal? RequestedScore,
    [Required, MaxLength(500)] string Reason,
    GradeResult? RequestedResult = null);
public sealed record SubstitutionRequest(Guid OriginalCourseId, Guid SubstituteCourseId, [Required, MaxLength(500)] string Reason);
public sealed record ReviewBody([MaxLength(500)] string? Comment);
