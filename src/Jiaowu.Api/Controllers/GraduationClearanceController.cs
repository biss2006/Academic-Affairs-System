using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Modules.Graduation.Application.Queries;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/graduation-clearance")]
public sealed class GraduationClearanceController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private const string Workers =
        Managers + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Counselor;

    private readonly ClearanceQueries queries = new(db, currentUserDataScope);
    private readonly ClearanceCommands commands = new(db, currentUserDataScope);

    [HttpGet("batches")]
    [Authorize(Roles = Workers)]
    public async Task<ActionResult> GetBatches(CancellationToken token) =>
        Respond(await queries.GetBatches(token));

    [HttpGet("batches/{id:guid}")]
    [Authorize(Roles = Workers)]
    public async Task<ActionResult> GetBatch(
        Guid id,
        [FromQuery] string? cursor = null,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? keyword = null,
        [FromQuery] string? progress = null,
        CancellationToken token = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<GraduationClearanceStudentCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("GraduationClearance.Messages.InvalidCursor"));
        return Respond(await queries.GetBatch(id, after, pageSize, keyword, progress, token));
    }

    [HttpPost("batches")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Create(
        GraduationClearanceBatchRequest request,
        CancellationToken token) =>
        Respond(await commands.Create(request, token));

    [HttpPost("batches/{id:guid}/generate")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Generate(Guid id, CancellationToken token) =>
        Respond(await commands.Generate(id, token));

    [HttpPut("records/{id:guid}")]
    [Authorize(Roles = Workers)]
    public async Task<ActionResult> UpdateRecord(
        Guid id,
        GraduationClearanceRecordRequest request,
        CancellationToken token) =>
        Respond(await commands.UpdateRecord(id, request, token));

    [HttpPost("batches/{id:guid}/close")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Close(Guid id, CancellationToken token) =>
        Respond(await commands.Close(id, token));

    [HttpGet("my-clearance")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyClearance(CancellationToken token) =>
        Respond(await queries.GetMyClearance(token));

    private ActionResult Respond(GraduationResult result) => result.Status switch
    {
        GraduationStatus.Found => Ok(result.Value),
        GraduationStatus.Created => Created(string.Empty, result.Value),
        GraduationStatus.Saved => NoContent(),
        GraduationStatus.Missing => NotFound(),
        GraduationStatus.Forbidden => Forbid(),
        GraduationStatus.Invalid when result.Detail is { } detail => ValidationProblem(detail),
        GraduationStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get("GraduationClearance.Messages.OperationFailed"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });
}
