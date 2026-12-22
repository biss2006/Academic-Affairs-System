using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Modules.Theses.Application.Commands;
using Jiaowu.Api.Modules.Theses.Application.Queries;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    [HttpGet("review-tasks")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> ReviewTasks([FromQuery] string? keyword, [FromQuery] int page = 1, CancellationToken ct = default,
        [FromQuery] ThesisProgress? progress = null) =>
        Respond(await new ProjectQueries(db, scope).ReviewTasks(keyword, page, ct, progress));

    [HttpGet("defense-tasks")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<IActionResult> DefenseTasks([FromQuery] string? keyword, [FromQuery] int page = 1, CancellationToken ct = default,
        [FromQuery] ThesisProgress? progress = null) =>
        Respond(await new ProjectQueries(db, scope).DefenseTasks(keyword, page, ct, progress));

    [HttpGet("projects/{id:guid}/workflow")]
    public async Task<IActionResult> Workflow(Guid id, CancellationToken ct) =>
        Respond(await new WorkflowQueries(db, scope).Workflow(id, ct));

    [HttpGet("manuscript-policy")]
    [Authorize(Roles = SystemRoles.Student)]
    public IActionResult ManuscriptPolicy() =>
        Respond(new AttachmentQueries(db, scope).ManuscriptPolicy());

    [HttpPost("projects/{id:guid}/manuscripts")]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    public Task<IActionResult> SubmitManuscript(Guid id, [FromForm] ThesisProposalCreate request, CancellationToken ct) =>
        ExecuteAsync(new ManuscriptCommands(db, scope, configuration, environment, logger).SubmitManuscript(id, request, ct));

    [HttpPost("projects/{id:guid}/manuscripts/{manuscriptId:guid}/advisor-review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> AdviseManuscript(Guid id, Guid manuscriptId, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new ManuscriptCommands(db, scope, configuration, environment, logger).AdviseManuscript(id, manuscriptId, request, ct));

    [HttpPut("projects/{id:guid}/manuscripts/{manuscriptId:guid}/reviewer")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> AssignReviewer(Guid id, Guid manuscriptId, ThesisReviewerAssignment request, CancellationToken ct) =>
        ExecuteAsync(new ManuscriptCommands(db, scope, configuration, environment, logger).AssignReviewer(id, manuscriptId, request, ct));

    [HttpPost("projects/{id:guid}/manuscripts/{manuscriptId:guid}/review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> ReviewManuscript(Guid id, Guid manuscriptId, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new ManuscriptCommands(db, scope, configuration, environment, logger).ReviewManuscript(id, manuscriptId, request, ct));

    [HttpGet("projects/{id:guid}/manuscripts/{manuscriptId:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadManuscript(Guid id, Guid manuscriptId, Guid attachmentId, CancellationToken ct) =>
        await DownloadAsync(await new AttachmentQueries(db, scope).DownloadManuscript(id, manuscriptId, attachmentId, ct), ct);

    [HttpGet("batches/{id:guid}/defense-panels")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> DefensePanels(Guid id, CancellationToken ct) =>
        Respond(await new WorkflowQueries(db, scope).DefensePanels(id, ct));

    [HttpPost("batches/{id:guid}/defense-panels")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> CreateDefensePanel(Guid id, ThesisDefensePanelRequest request, CancellationToken ct) =>
        ExecuteAsync(new DefenseCommands(db, scope).CreateDefensePanel(id, request, ct));

    [HttpPut("batches/{id:guid}/defense-panels/{panelId:guid}")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> EditDefensePanel(Guid id, Guid panelId, ThesisDefensePanelRequest request, CancellationToken ct) =>
        ExecuteAsync(new DefenseCommands(db, scope).EditDefensePanel(id, panelId, request, ct));

    [HttpPost("projects/{id:guid}/defense-rounds")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> ScheduleDefense(Guid id, ThesisDefenseSchedule request, CancellationToken ct) =>
        ExecuteAsync(new DefenseCommands(db, scope).ScheduleDefense(id, request, ct));

    [HttpPost("projects/{id:guid}/defense-rounds/{roundId:guid}/decision")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> RecordDefense(Guid id, Guid roundId, ThesisDefenseResult request, CancellationToken ct) =>
        ExecuteAsync(new DefenseCommands(db, scope).RecordDefense(id, roundId, request, ct));

    [HttpGet("batches/{id:guid}/results")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> BatchResults(Guid id, [FromQuery] int page = 1, CancellationToken ct = default) =>
        Respond(await new WorkflowQueries(db, scope).BatchResults(id, page, ct));

    [HttpPost("batches/{id:guid}/publish-results")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> PublishResults(Guid id, ThesisPublishRequest request, CancellationToken ct) =>
        ExecuteAsync(new DefenseCommands(db, scope).PublishResults(id, request, ct));
}
