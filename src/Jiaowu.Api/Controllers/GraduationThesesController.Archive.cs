using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Modules.Theses.Application.Commands;
using Jiaowu.Api.Modules.Theses.Application.Queries;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    [HttpGet("projects/{id:guid}/archive")]
    public async Task<IActionResult> ArchiveDetails(Guid id, CancellationToken ct) =>
        Respond(await new ArchiveQueries(db, scope).ArchiveDetails(id, ct));

    [HttpGet("final-policy")]
    [Authorize(Roles = SystemRoles.Student)]
    public IActionResult FinalPolicy() =>
        Respond(new AttachmentQueries(db, scope).FinalPolicy());

    [HttpPost("projects/{id:guid}/final-submissions")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public Task<IActionResult> SubmitFinal(Guid id, [FromForm] ThesisProposalCreate request, CancellationToken ct) =>
        ExecuteAsync(new ArchiveCommands(db, scope, configuration, environment, logger).SubmitFinal(id, request, ct));

    [HttpPost("projects/{id:guid}/final-submissions/{submissionId:guid}/review")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> ReviewFinal(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new ArchiveCommands(db, scope, configuration, environment, logger).ReviewFinal(id, submissionId, request, ct));

    [HttpGet("projects/{id:guid}/final-submissions/{submissionId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadFinal(Guid id, Guid submissionId, Guid attachmentId, CancellationToken ct) =>
        await DownloadAsync(await new AttachmentQueries(db, scope).DownloadFinal(id, submissionId, attachmentId, ct), ct);

    [HttpGet("batches/{id:guid}/archive-export")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> ExportArchive(Guid id, CancellationToken ct) =>
        Respond(await new ArchiveQueries(db, scope).ExportArchive(id, ct));
}
