using Jiaowu.Api.Modules.Graduation.Application.Commands;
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

    private ActionResult ApplicationResponse(ApprovalCommandResult result) => result switch
    {
        CourseApplicantMissing => StudentNotFound(),
        { Status: ApprovalCommandStatus.Invalid, Detail: { } detail } => BadRequest(new { message = detail }),
        _ => this.ApprovalResponse(result, ConflictProblem)
    };

    private ApprovalQueryScope QueryScope => new(db, scope.Current);
    private ApprovalProgressQueries ProgressQueries => new(db, QueryScope);
    private ApprovalPendingQueries PendingQueries => new(db, QueryScope);
    private CourseReviewCommand CourseReview => new(db, scope.Current);

    private GradeModificationCommand GradeChanges => new(db, QueryScope, new GradeCorrectionPolicy(),
        [new GradeCorrectionStatistics(db, studentAcademicStatistics), new GraduationQueue(db)]);

    [HttpGet("workflow-settings")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetWorkflowSettings(CancellationToken ct) =>
        Ok(await Routing.SettingsAsync(ct));

    [HttpPut("workflow-settings/{type}")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult> UpdateWorkflowSetting(string type, ApprovalRouteSettingRequest request, CancellationToken ct) =>
        this.ApprovalResponse(await new ApprovalSettingsCommand(db).SaveRouteAsync(type, request.ReviewerRole, ct), ConflictProblem);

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
        if (progress is null) return NotFound();
        if (scope.Current.IsInRole(SystemRoles.Student))
            progress = progress with { Reminder = await new CourseReminder(db, scope.Current.UserId).GetAsync(type, id, ct) };
        return Ok(progress);
    }

    [HttpPost("progress/{type}/{id:guid}/remind")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Remind(string type, Guid id, CancellationToken ct) =>
        this.ApprovalResponse(await new CourseReminder(db, scope.Current.UserId).SendAsync(type, id, ct), ConflictProblem);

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

    [HttpGet("course-efficiency")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CourseEfficiency(CancellationToken ct)
    {
        var stats = await new ApprovalReviewedQueries(db, QueryScope).EfficiencyAsync(ct);
        return stats is null ? NoContent() : Ok(stats);
    }

    [HttpGet("pending")]
    [Authorize(Roles = Managers + "," + SystemRoles.Teacher + "," + SystemRoles.Counselor + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult<ApprovalPendingResult>> GetPending(
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default,
        bool oldestFirst = false,
        string? type = null,
        int? overdueHours = null, bool deadlineOnly = false)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000)
            return ValidationProblem(SharedResourceText.Get("Approvals.Pagination.Invalid"));
        if (overdueHours is < 1 or > 8760)
            return ValidationProblem(SharedResourceText.Get("Approvals.Settings.WaitDurationRange"));

        return Ok(await PendingQueries.ListAsync(page, pageSize, oldestFirst, type, overdueHours, ct, deadlineOnly));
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
    public async Task<ActionResult> GetMyExemptions(CancellationToken ct) =>
        StudentResponse(await Personal.ExemptionsAsync(ct));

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
        this.ApprovalResponse(await CourseReview.Exemption(id, true, body?.Comment, ct), ConflictProblem);

    [HttpPost("exemptions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectExemption(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        this.ApprovalResponse(await CourseReview.Exemption(id, false, body.Comment, ct), ConflictProblem);

    // ═══════════════ Deferred Exam ═══════════════
    [HttpGet("deferred/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyDeferred(CancellationToken ct) =>
        StudentResponse(await Personal.DeferredAsync(ct));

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
        this.ApprovalResponse(await CourseReview.Deferred(id, true, body?.Comment, ct), ConflictProblem);

    [HttpPost("deferred/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectDeferred(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        this.ApprovalResponse(await CourseReview.Deferred(id, false, body.Comment, ct), ConflictProblem);

    // ═══════════════ Grade Modification (3-level) ═══════════════
    [HttpPost("grade-modifications")]
    [Authorize(Roles = Teachers)]
    [ApprovalWindow("GradeModification")]
    public async Task<ActionResult> ApplyGradeMod(GradeModRequest req, CancellationToken ct) =>
        this.ApprovalResponse(await GradeChanges.ApplyAsync(req.GradeRecordId, req.RequestedScore, req.RequestedResult, req.Reason, ct), ConflictProblem);

    [HttpPost("grade-modifications/{id:guid}/college-approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CollegeApproveGradeMod(Guid id, CancellationToken ct) =>
        this.ApprovalResponse(await GradeChanges.CollegeApproveAsync(id, ct), ConflictProblem);

    [HttpPost("grade-modifications/{id:guid}/approve")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> FinalApproveGradeMod(Guid id, CancellationToken ct) =>
        this.ApprovalResponse(await GradeChanges.FinalApproveAsync(id, ct), ConflictProblem);

    [HttpPost("grade-modifications/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectGradeMod(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        this.ApprovalResponse(await GradeChanges.RejectAsync(id, body.Comment, ct), ConflictProblem);

    // ═══════════════ Course Substitution ═══════════════
    [HttpGet("substitutions/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMySubstitutions(CancellationToken ct) =>
        StudentResponse(await Personal.SubstitutionsAsync(ct));

    [HttpPost("substitutions")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("CourseSubstitution")]
    public async Task<ActionResult> ApplySubstitution(SubstitutionRequest req, CancellationToken ct) =>
        ApplicationResponse(await Applications.SubstituteAsync(req.OriginalCourseId, req.SubstituteCourseId, req.Reason, ct));

    [HttpPost("substitutions/{id:guid}/approve")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ApproveSubstitution(Guid id, CancellationToken ct, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewBody? body = null) =>
        this.ApprovalResponse(await CourseReview.Substitution(id, true, body?.Comment, ct), ConflictProblem);

    [HttpPost("substitutions/{id:guid}/reject")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> RejectSubstitution(Guid id, [FromBody] ReviewBody body, CancellationToken ct) =>
        this.ApprovalResponse(await CourseReview.Substitution(id, false, body.Comment, ct), ConflictProblem);

    // ═══════════════ Student course options ═══════════════
    [HttpGet("my-courses")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyEnrolledCourses(CancellationToken ct) =>
        StudentResponse(await Personal.CoursesAsync(ct));

    [HttpGet("my-grades")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyGrades(CancellationToken ct) =>
        StudentResponse(await Personal.GradesAsync(ct));

    [HttpGet("grade-records")]
    [Authorize(Roles = Teachers)]
    public async Task<ActionResult> GetGradeRecordsForMod(CancellationToken ct) =>
        Ok(await Personal.GradeRecordsAsync(ct));

    // ═══════════════ Helpers ═══════════════
    private PersonalApprovalQueries Personal => new(db, QueryScope);
    private ActionResult StudentResponse<T>(List<T>? items) => items is null ? StudentNotFound() : Ok(items);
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
