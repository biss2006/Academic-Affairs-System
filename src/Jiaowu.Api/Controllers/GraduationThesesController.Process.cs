using Jiaowu.Api.Modules.Theses.Application.Commands;
using Jiaowu.Api.Modules.Theses.Application.Queries;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    [HttpGet("projects/{id:guid}/process")]
    public async Task<IActionResult> ProcessDetails(Guid id, CancellationToken ct) =>
        Respond(await new ProcessQueries(db, scope).ProcessDetails(id, ct));

    [HttpPost("projects/{id:guid}/process")]
    public Task<IActionResult> CreateProcessRecord(Guid id, ThesisProcessCreate request, CancellationToken ct) =>
        ExecuteAsync(new ProcessCommands(db, scope).CreateProcessRecord(id, request, ct));

    [HttpPost("projects/{id:guid}/process/{recordId:guid}/withdraw")]
    public Task<IActionResult> WithdrawProcess(Guid id, Guid recordId, ThesisRevision request, CancellationToken ct) =>
        ExecuteAsync(new ProcessCommands(db, scope).WithdrawProcess(id, recordId, request, ct));

    [HttpPost("projects/{id:guid}/process/{recordId:guid}/{operation}")]
    public Task<IActionResult> ReviewProcess(Guid id, Guid recordId, string operation, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new ProcessCommands(db, scope).ReviewProcess(id, recordId, operation, request, ct));
}
