using System.Net.Mime;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Theses.Application.Commands;
using Jiaowu.Api.Modules.Theses.Application.Queries;
using Jiaowu.Api.Modules.Theses.Application;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ThesisAccess.Participants)]
[Route("api/graduation-theses")]
public sealed partial class GraduationThesesController(
    AppDbContext db,
    ICurrentUserDataScope scope,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ILogger<GraduationThesesController> logger) : ControllerBase
{
    private const string Managers = ThesisAccess.Managers;

    [HttpGet("batches")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Batches(CancellationToken ct) =>
        Respond(await new ProjectQueries(db, scope).Batches(ct));

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> CreateBatch(ThesisBatchCreate request, CancellationToken ct) =>
        ExecuteAsync(new BatchCommands(db, scope).CreateBatch(request, ct));

    [HttpPut("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> UpdateBatch(Guid id, ThesisBatchUpdate request, CancellationToken ct) =>
        ExecuteAsync(new BatchCommands(db, scope).UpdateBatch(id, request, ct));

    [HttpPost("batches/{id:guid}/open")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> OpenBatch(Guid id, ThesisRevision request, CancellationToken ct) =>
        ExecuteAsync(new BatchCommands(db, scope).OpenBatch(id, request, ct));

    [HttpDelete("batches/{id:guid}")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> DeleteBatch(Guid id, [FromQuery] Guid revision, CancellationToken ct) =>
        ExecuteAsync(new BatchCommands(db, scope).DeleteBatch(id, revision, ct));

    [HttpPost("batches/{id:guid}/students")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> ImportStudents(Guid id, ThesisStudentImport request, CancellationToken ct) =>
        ExecuteAsync(new BatchCommands(db, scope).ImportStudents(id, request, ct));

    [HttpGet("batches/{id:guid}/advisors")]
    public async Task<IActionResult> Advisors(Guid id, [FromQuery] string? keyword, CancellationToken ct) =>
        Respond(await new ProjectQueries(db, scope).Advisors(id, keyword, ct));

    [HttpGet("batches/{id:guid}/projects")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> BatchProjects(Guid id, [FromQuery] string? keyword,
        [FromQuery] ThesisProposalStatus? status, [FromQuery] int page = 1, CancellationToken ct = default,
        [FromQuery] ThesisProgress? progress = null, [FromQuery] ThesisArchiveStatus? archiveStatus = null) =>
        Respond(await new ProjectQueries(db, scope).BatchProjects(id, keyword, status, page, ct, progress, archiveStatus));

    [HttpGet("my-projects")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> MyProjects([FromQuery] int page = 1, CancellationToken ct = default) =>
        Respond(await new ProjectQueries(db, scope).MyProjects(page, ct));

    [HttpGet("advisees")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> Advisees([FromQuery] string? keyword, [FromQuery] ThesisProposalStatus? status,
        [FromQuery] int page = 1, CancellationToken ct = default, [FromQuery] ThesisProgress? progress = null) =>
        Respond(await new ProjectQueries(db, scope).Advisees(keyword, status, page, ct, progress));

    [HttpGet("projects/{id:guid}")]
    public async Task<IActionResult> Project(Guid id, CancellationToken ct) =>
        Respond(await new ProjectQueries(db, scope).Project(id, ct));

    [HttpPut("projects/{id:guid}/assignment")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> Assign(Guid id, ThesisAssignment request, CancellationToken ct) =>
        ExecuteAsync(new BatchCommands(db, scope).Assign(id, request, ct));

    [HttpDelete("projects/{id:guid}")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> RemoveStudent(Guid id, [FromQuery] Guid revision, CancellationToken ct) =>
        ExecuteAsync(new BatchCommands(db, scope).RemoveStudent(id, revision, ct));

    [HttpGet("proposal-policy")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> ProposalPolicy(CancellationToken ct) =>
        Respond(await new AttachmentQueries(db, scope).ProposalPolicy(ct));

    [HttpPost("projects/{id:guid}/proposals")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public Task<IActionResult> Submit(Guid id, [FromForm] ThesisProposalCreate request, CancellationToken ct) =>
        ExecuteAsync(new ProposalCommands(db, scope, configuration, environment, logger).Submit(id, request, ct));

    [HttpPost("projects/{id:guid}/proposals/{submissionId:guid}/review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> Review(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new ProposalCommands(db, scope, configuration, environment, logger).Review(id, submissionId, request, ct));

    [HttpGet("projects/{id:guid}/proposals/{submissionId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid submissionId, Guid attachmentId, CancellationToken ct) =>
        await DownloadAsync(await new AttachmentQueries(db, scope).Download(id, submissionId, attachmentId, ct), ct);

    private async Task<IActionResult> ExecuteAsync(Task<ThesisResult> operation) =>
        Respond(await ThesisCommand.ExecuteAsync(db, operation));

    private async Task<IActionResult> DownloadAsync(ThesisResult result, CancellationToken ct)
    {
        if (result is not ThesisResult.Attachment attachment) return Respond(result);
        var file = attachment.Metadata;
        Response.ContentType = MediaTypeNames.Application.Octet;
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.ContentLength = file.Length;
        await new ApprovalAttachmentStorage(configuration, environment).CopyToAsync(file.StorageProvider, file.StorageKey, Response.Body, ct);
        return new EmptyResult();
    }

    private IActionResult Respond(ThesisResult result) => result switch
    {
        ThesisResult.Data data => Ok(data.Value),
        ThesisResult.Saved => NoContent(),
        ThesisResult.Denied => Forbid(),
        ThesisResult.Missing => NotFound(),
        ThesisResult.Invalid { Message: null } => BadRequest(),
        ThesisResult.Invalid invalid => BadRequest(new { message = invalid.Message }),
        ThesisResult.Changed changed => Conflict(new { message = changed.Message }),
        ThesisResult.Workbook workbook => File(workbook.Bytes, Infrastructure.Excel.ExcelWorkbookHelper.ContentType, workbook.Name),
        _ => throw new InvalidOperationException()
    };
}
