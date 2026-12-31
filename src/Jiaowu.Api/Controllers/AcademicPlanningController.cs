using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Queries;
using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.Student)]
[Route("api/student/academic-planning")]
public sealed class AcademicPlanningController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private readonly AcademicPlanningQueries queries = new(db, currentUserDataScope);

    [HttpGet]
    public async Task<ActionResult> Get(CancellationToken cancellationToken) =>
        Respond(await queries.Get(cancellationToken));

    [HttpPost("simulate")]
    public async Task<ActionResult> Simulate(
        AcademicPlanningRequest request,
        CancellationToken cancellationToken) =>
        Respond(await queries.Simulate(request, cancellationToken));

    private ActionResult Respond(GraduationResult result) => result.Status switch
    {
        GraduationStatus.Found => Ok(result.Value),
        GraduationStatus.Invalid when result.Detail is { } detail => ValidationProblem(detail),
        GraduationStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("AcademicPlanning.Messages.PlanningUnavailable"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
