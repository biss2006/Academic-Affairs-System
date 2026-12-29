using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Approvals.Application;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Application;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Commands;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Queries;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/comprehensive-assessments")]
public sealed class ComprehensiveAssessmentsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.StudentAffairsAdmin;
    private const string SchemeEditors = Managers + "," + SystemRoles.CollegeAdmin;
    private const string Reviewers = SchemeEditors + "," + SystemRoles.Counselor;
    private const string Readers = Reviewers + "," + SystemRoles.Leader;

    private AssessmentReviewAccess ReviewAccess => new(db, currentUserDataScope.Current);
    private AssessmentReviewCommand ReviewCommand => new(db, ReviewAccess);

    [HttpGet("schemes")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> GetSchemes(CancellationToken token) =>
        Respond(await new CatalogQueries(db, ReviewAccess).GetSchemes(token));

    [HttpPost("schemes")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> CreateScheme(ComprehensiveAssessmentSchemeRequest request, CancellationToken token) =>
        Respond(await new SchemeCommands(db, ReviewAccess, localizer).CreateScheme(request, token));

    [HttpPost("schemes/{id:guid}/publish")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> PublishScheme(Guid id, CancellationToken token) =>
        Respond(await new SchemeCommands(db, ReviewAccess, localizer).PublishScheme(id, token));

    [HttpPut("schemes/{id:guid}")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> UpdateScheme(Guid id, ComprehensiveAssessmentSchemeRequest request, CancellationToken token) =>
        Respond(await new SchemeCommands(db, ReviewAccess, localizer).UpdateScheme(id, request, token));

    [HttpDelete("schemes/{id:guid}")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> DeleteScheme(Guid id, CancellationToken token) =>
        Respond(await new SchemeCommands(db, ReviewAccess, localizer).DeleteScheme(id, token));

    [HttpGet("batches")]
    [Authorize(Roles = Readers + "," + SystemRoles.Student)]
    public async Task<ActionResult> GetBatches(CancellationToken token) =>
        Respond(await new CatalogQueries(db, ReviewAccess).GetBatches(token));

    [HttpPost("batches")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> CreateBatch(ComprehensiveAssessmentBatchRequest request, CancellationToken token) =>
        Respond(await new BatchCommands(db, ReviewAccess, localizer).CreateBatch(request, token));

    [HttpPost("batches/{id:guid}/status")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> ChangeBatchStatus(Guid id, ChangeAssessmentBatchStatusRequest request, CancellationToken token) =>
        Respond(await new BatchCommands(db, ReviewAccess, localizer).ChangeBatchStatus(id, request, token));

    [HttpPut("batches/{id:guid}/schedule")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> UpdateSchedule(Guid id, ComprehensiveAssessmentScheduleRequest request, CancellationToken token) =>
        Respond(await new BatchCommands(db, ReviewAccess, localizer).UpdateSchedule(id, request, token));

    [HttpPost("batches/{id:guid}/calculate-live")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> QueueLiveCalculation(Guid id, CancellationToken token) =>
        Respond(await new CalculationCommands(db, ReviewAccess, localizer).QueueLiveCalculation(id, token));

    [HttpPost("batches/{id:guid}/calculate")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> QueueCalculation(Guid id, CancellationToken token) =>
        Respond(await new CalculationCommands(db, ReviewAccess, localizer).QueueCalculation(id, token));

    [HttpPost("batches/{id:guid}/dimensions/{dimensionId:guid}/lock")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> LockDimension(
        Guid id, Guid dimensionId, LockAssessmentDimensionRequest request, CancellationToken token) =>
        Respond(await new CalculationCommands(db, ReviewAccess, localizer).LockDimension(id, dimensionId, request, token));

    [HttpPost("batches/{id:guid}/dimensions/{dimensionId:guid}/unlock")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UnlockDimension(
        Guid id, Guid dimensionId, UnlockAssessmentDimensionRequest request, CancellationToken token) =>
        Respond(await new CalculationCommands(db, ReviewAccess, localizer).UnlockDimension(id, dimensionId, request, token));

    [HttpPost("batches/{id:guid}/publicize")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> Publicize(Guid id, PublicationRequest request, CancellationToken token) =>
        Respond(await new PublicationCommands(db, ReviewAccess, localizer).Publicize(id, request, token));

    [HttpPost("batches/{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Publish(Guid id, PublicationRequest request, CancellationToken token) =>
        Respond(await new PublicationCommands(db, ReviewAccess, localizer).Publish(id, request, token));

    [HttpGet("batches/{id:guid}/results")]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> GetResults(
        Guid id, int page = 1, int pageSize = 30, string? keyword = null,
        int? grade = null, Guid? collegeId = null, Guid? majorId = null, Guid? classId = null,
        CancellationToken token = default) =>
        Respond(await new ResultQueries(db, ReviewAccess).GetResults(id, page, pageSize, keyword, grade, collegeId, majorId, classId, token));

    [HttpGet("batches/{id:guid}/live-results")]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> GetLiveResults(
        Guid id, int page = 1, int pageSize = 30, string? keyword = null,
        int? grade = null, Guid? collegeId = null, Guid? majorId = null, Guid? classId = null,
        CancellationToken token = default) =>
        Respond(await new ResultQueries(db, ReviewAccess).GetLiveResults(id, page, pageSize, keyword, grade, collegeId, majorId, classId, token));

    [HttpGet("batches/{id:guid}/result-filter-options")]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> GetResultFilterOptions(Guid id, CancellationToken token) =>
        Respond(await new ResultQueries(db, ReviewAccess).GetResultFilterOptions(id, token));

    [HttpGet("batches/{id:guid}/export.xlsx")]
    [Authorize(Roles = Readers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? classId = null, CancellationToken token = default, bool columnsOnly = false, string? columns = null, string? format = null) =>
        Respond(await new ExportQueries(db, ReviewAccess).ExportResults(id, keyword, grade, collegeId, majorId, classId, token, columnsOnly, columns, format));

    [HttpGet("batches/{id:guid}/live-results/export.xlsx")]
    [Authorize(Roles = Readers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportLiveResults(
        Guid id, string? keyword = null, int? grade = null, Guid? collegeId = null,
        Guid? majorId = null, Guid? classId = null, CancellationToken token = default, bool columnsOnly = false, string? columns = null, string? format = null) =>
        Respond(await new ExportQueries(db, ReviewAccess).ExportLiveResults(id, keyword, grade, collegeId, majorId, classId, token, columnsOnly, columns, format));

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken token) =>
        Respond(await new StudentQueries(db, ReviewAccess).Mine(token));

    [HttpGet("mine/live")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> MyLive(CancellationToken token) =>
        Respond(await new StudentQueries(db, ReviewAccess).MyLive(token));

    [HttpGet("declarations/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> MyDeclarations(CancellationToken token) =>
        Respond(await new DeclarationQueries(db, ReviewAccess).MyDeclarations(token));

    [HttpPost("declarations")]
    [Authorize(Roles = SystemRoles.Student)]
    public Task<ActionResult> CreateDeclaration(ComprehensiveAssessmentDeclarationRequest request, CancellationToken token) => CreateDeclarationCore(request, null, null, token);

    [HttpPost("declarations-with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public Task<ActionResult> CreateDeclarationWithAttachments([FromForm] AssessmentDeclarationWithAttachments request,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ComprehensiveAssessmentsController> logger, CancellationToken token) =>
        CreateDeclarationCore(new ComprehensiveAssessmentDeclarationRequest(request.BatchId, request.RuleId, request.Title,
            request.OccurredOn, request.EvidenceDescription, request.EvidenceUrl), request.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), token);

    private async Task<ActionResult> CreateDeclarationCore(ComprehensiveAssessmentDeclarationRequest request,
        IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken token) =>
        Respond(await new DeclarationCommands(db, ReviewAccess, localizer).CreateDeclarationCore(request, files, upload, token));

    [HttpPut("declarations/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public Task<ActionResult> UpdateDeclaration(Guid id, ComprehensiveAssessmentDeclarationRequest request, CancellationToken token) => UpdateDeclarationCore(id, request, null, null, token);

    [HttpPut("declarations/{id:guid}/with-attachments")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public Task<ActionResult> UpdateDeclarationWithAttachments(Guid id, [FromForm] AssessmentDeclarationWithAttachments request,
        [FromServices] IConfiguration configuration, [FromServices] IWebHostEnvironment environment,
        [FromServices] ILogger<ComprehensiveAssessmentsController> logger, CancellationToken token) =>
        UpdateDeclarationCore(id, new ComprehensiveAssessmentDeclarationRequest(request.BatchId, request.RuleId, request.Title,
            request.OccurredOn, request.EvidenceDescription, request.EvidenceUrl), request.Files,
            new PreparedApprovalAttachments(configuration, environment, logger), token);

    private async Task<ActionResult> UpdateDeclarationCore(Guid id, ComprehensiveAssessmentDeclarationRequest request,
        IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken token) =>
        Respond(await new DeclarationCommands(db, ReviewAccess, localizer).UpdateDeclarationCore(id, request, files, upload, token));

    [HttpDelete("declarations/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> DeleteDeclaration(Guid id, CancellationToken token) =>
        Respond(await new DeclarationCommands(db, ReviewAccess, localizer).DeleteDeclaration(id, RemoveAttachments, token));

    [HttpPost("declarations/{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> WithdrawDeclaration(Guid id, CancellationToken token) =>
        Respond(await new DeclarationCommands(db, ReviewAccess, localizer).WithdrawDeclaration(id, token));

    [HttpPost("declarations/{id:guid}/submit")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("AssessmentDeclaration")]
    public async Task<ActionResult> SubmitDeclaration(Guid id, CancellationToken token) =>
        Respond(await new DeclarationCommands(db, ReviewAccess, localizer).SubmitDeclaration(id, token));

    [HttpGet("declarations/pending")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> PendingDeclarations(
        int page = 1, int pageSize = 30, Guid? batchId = null, string? keyword = null,
        CancellationToken token = default, Guid? id = null) =>
        Respond(await new DeclarationQueries(db, ReviewAccess).PendingDeclarations(page, pageSize, batchId, keyword, token, id));

    [HttpPost("declarations/{id:guid}/review")]
    [Authorize(Roles = Reviewers)]
    public async Task<ActionResult> ReviewDeclaration(Guid id, ReviewAssessmentDeclarationRequest request, CancellationToken token) =>
        this.ApprovalResponse(await ReviewCommand.ReviewDeclarationAsync(id, request.Approved, request.ApprovedScore, request.Comment, token), ConflictProblem);

    [HttpPost("appeals")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("AssessmentAppeal")]
    public async Task<ActionResult> CreateAppeal(ComprehensiveAssessmentAppealRequest request, CancellationToken token) =>
        Respond(await new AppealCommands(db, ReviewAccess, localizer).CreateAppeal(request, token));

    [HttpGet("appeals")]
    [Authorize(Roles = Reviewers + "," + SystemRoles.Student)]
    public async Task<ActionResult> GetAppeals(
        int page = 1, int pageSize = 30, Guid? batchId = null,
        ComprehensiveAssessmentAppealStatus? status = null, string? keyword = null,
        CancellationToken token = default, Guid? id = null) =>
        Respond(await new DeclarationQueries(db, ReviewAccess).GetAppeals(page, pageSize, batchId, status, keyword, token, id));

    [HttpPost("appeals/{id:guid}/review")]
    [Authorize(Roles = SchemeEditors)]
    public async Task<ActionResult> ReviewAppeal(Guid id, ReviewAssessmentAppealRequest request, CancellationToken token) =>
        this.ApprovalResponse(await ReviewCommand.ReviewAppealAsync(id, request.Approved, request.Comment, token), ConflictProblem);

    private ActionResult Respond(AssessmentResult result) => result switch
    {
        AssessmentResult.Data data => Ok(data.Value),
        AssessmentResult.Added added => Created(string.Empty, added.Value),
        AssessmentResult.Queued queued => Accepted(queued.Value),
        AssessmentResult.Workbook workbook => File(workbook.Bytes, ExcelWorkbookHelper.ContentType, workbook.Name),
        AssessmentResult.Table table => TabularExport.Create(this, table.Title, table.Headers, table.Rows, table.Columns, table.Format),
        AssessmentResult.Invalid invalid => ValidationProblem(invalid.Detail),
        AssessmentResult.Blocked blocked => ConflictProblem(blocked.Detail),
        AssessmentResult.UploadError error => BadRequest(error.Value),
        AssessmentResult.Changed changed => Conflict(changed.Value),
        AssessmentResult.Saved => NoContent(),
        AssessmentResult.Missing missing => missing.Detail is null ? NotFound() : NotFound(missing.Detail),
        AssessmentResult.Denied => Forbid(),
        _ => throw new InvalidOperationException()
    };

    private async Task RemoveAttachments(IReadOnlyList<ApprovalAttachment> attachments)
    {
        if (HttpContext?.RequestServices is { } services &&
            services.GetService<IConfiguration>() is { } configuration && services.GetService<IWebHostEnvironment>() is { } environment)
        {
            var storage = new ApprovalAttachmentStorage(configuration, environment);
            var logger = services.GetService<ILogger<ComprehensiveAssessmentsController>>();
            foreach (var attachment in attachments)
                try { await storage.DeleteAsync(attachment.StorageProvider, attachment.StorageKey, CancellationToken.None); }
                catch (Exception ex) { logger?.LogError(ex, "Failed to remove deleted declaration attachment {StorageKey}.", attachment.StorageKey); }
        }
    }

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Status = StatusCodes.Status409Conflict,
        Title = SharedResourceText.Get(localizer, "Assessments.Errors.Title"),
        Detail = detail
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);

}

public sealed class AssessmentDeclarationWithAttachments
{
    public Guid BatchId { get; init; }
    public Guid RuleId { get; init; }
    [Required, MaxLength(200)] public string Title { get; init; } = "";
    public DateOnly OccurredOn { get; init; }
    [MaxLength(1000)] public string? EvidenceDescription { get; init; }
    [MaxLength(500)] public string? EvidenceUrl { get; init; }
    public List<IFormFile> Files { get; init; } = [];
}
