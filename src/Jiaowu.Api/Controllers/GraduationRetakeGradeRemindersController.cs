using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Modules.Graduation.Application.Queries;
using Jiaowu.Api.Modules.Graduation.Contracts;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
[Route("api/graduation-audits/batches/{batchId:guid}/retake-grade-reminder")]
public sealed class GraduationRetakeGradeRemindersController(
    AppDbContext db, TimeProvider timeProvider) : ControllerBase
{
    private readonly RetakeReminderQueries queries = new(new RetakeReminderStore(db));
    private readonly RetakeReminderCommands commands = new(db, timeProvider);

    [HttpGet]
    public async Task<ActionResult> Get(Guid batchId, CancellationToken token) =>
        Respond(await queries.Get(batchId, token));

    [HttpPut]
    public async Task<ActionResult> Save(Guid batchId, GraduationRetakeGradeReminderRequest request, CancellationToken token) =>
        Respond(await commands.Save(batchId, request, token));

    [HttpDelete]
    public async Task<ActionResult> Cancel(Guid batchId, CancellationToken token) =>
        Respond(await commands.Cancel(batchId, token));

    private ActionResult Respond(GraduationResult result) => result.Status switch
    {
        GraduationStatus.Missing => NotFound(),
        GraduationStatus.Found => result.Value is null ? NoContent() : Ok(result.Value),
        GraduationStatus.Saved => NoContent(),
        GraduationStatus.Invalid => ValidationProblem(detail: result.Detail),
        GraduationStatus.Conflict => Conflict(new ProblemDetails { Detail = result.Detail }),
        _ => throw new InvalidOperationException()
    };
}
