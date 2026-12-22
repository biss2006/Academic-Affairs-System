using Jiaowu.Api.Modules.Theses.Application.Commands;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    [HttpPost("projects/{id:guid}/defense-eligibility")]
    [Authorize(Roles = Managers)]
    public Task<IActionResult> ReviewDefenseEligibility(Guid id, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new ManuscriptCommands(db, scope, configuration, environment, logger).ReviewDefenseEligibility(id, request, ct));

    [HttpPost("projects/{id:guid}/final-submissions/{submissionId:guid}/advisor-review")]
    [Authorize(Roles = Domain.Identity.SystemRoles.Teacher)]
    public Task<IActionResult> AdviseFinal(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct) =>
        ExecuteAsync(new ArchiveCommands(db, scope, configuration, environment, logger).AdviseFinal(id, submissionId, request, ct));
}
