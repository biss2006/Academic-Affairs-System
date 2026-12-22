using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Modules.Theses.Application.Commands;
using Jiaowu.Api.Modules.Theses.Application.Queries;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    [HttpGet("selection-batches")]
    public async Task<IActionResult> SelectionBatchList(CancellationToken ct) =>
        Respond(await new SelectionQueries(db, scope).SelectionBatchList(ct));

    [HttpGet("batches/{id:guid}/selection")]
    public async Task<IActionResult> SelectionDetails(Guid id, CancellationToken ct) =>
        Respond(await new SelectionQueries(db, scope).SelectionDetails(id, ct));

    [HttpPost("batches/{id:guid}/topics")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> ProposeTopic(Guid id, ThesisTopicRequest request, CancellationToken ct) =>
        ExecuteAsync(new SelectionCommands(db, scope).ProposeTopic(id, request, ct));

    [HttpPost("topics/{id:guid}/review")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> ReviewTopic(Guid id, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new SelectionCommands(db, scope).ReviewTopic(id, request, ct));

    [HttpPut("topics/{id:guid}")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> ReviseTopic(Guid id, ThesisTopicRequest request, CancellationToken ct) =>
        ExecuteAsync(new SelectionCommands(db, scope).ReviseTopic(id, request, ct));

    [HttpPost("projects/{id:guid}/selection-applications")]
    [Authorize(Roles = SystemRoles.Student)]
    public Task<IActionResult> ApplyTopic(Guid id, ThesisSelectionRequest request, CancellationToken ct) =>
        ExecuteAsync(new SelectionCommands(db, scope).ApplyTopic(id, request, ct));

    [HttpPost("selection-applications/{id:guid}/withdraw")]
    [Authorize(Roles = SystemRoles.Student)]
    public Task<IActionResult> WithdrawSelection(Guid id, ThesisRevision request, CancellationToken ct) =>
        ExecuteAsync(new SelectionCommands(db, scope).WithdrawSelection(id, request, ct));

    [HttpPost("selection-applications/{id:guid}/advisor-review")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public Task<IActionResult> AcceptSelection(Guid id, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new SelectionCommands(db, scope).AcceptSelection(id, request, ct));

    [HttpPost("selection-applications/{id:guid}/confirm")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> ConfirmSelection(Guid id, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new SelectionCommands(db, scope).ConfirmSelection(id, request, ct));
}
