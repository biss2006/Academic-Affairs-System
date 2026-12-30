using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Evaluations.Application;
using Jiaowu.Api.Modules.Evaluations.Application.Commands;
using Jiaowu.Api.Modules.Evaluations.Application.Queries;
using Jiaowu.Api.Modules.Evaluations.Contracts;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/evaluations")]
public sealed class EvaluationsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string AdminRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    private const string StaffRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Teacher + "," +
        SystemRoles.Leader;

    private readonly EvaluationQueries evaluationQueries = new(db, currentUserDataScope.Current);
    private readonly SetupCommands setupCommands = new(db);
    private readonly StudentEvaluationCommands studentEvaluationCommands = new(db, currentUserDataScope.Current);
    private readonly EvaluationResults evaluationResults = new(db, currentUserDataScope.Current);
    private readonly ImprovementQueries improvementQueries = new(db, currentUserDataScope.Current);
    private readonly ImprovementCommands improvementCommands = new(db, currentUserDataScope.Current);

    // ── Admin: Manage setups ────────────────────────────────────────

    [HttpGet("setups")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> GetSetups(CancellationToken cancellationToken) =>
        Respond(await evaluationQueries.GetSetups(cancellationToken));

    [HttpPost("setups")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> CreateSetup(
        EvaluationSetupRequest request,
        CancellationToken cancellationToken) =>
        Respond(await setupCommands.CreateSetup(request, cancellationToken));

    [HttpPut("setups/{id:guid}")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> UpdateSetup(
        Guid id,
        EvaluationSetupRequest request,
        CancellationToken cancellationToken) =>
        Respond(await setupCommands.UpdateSetup(id, request, cancellationToken));

    [HttpPost("setups/{id:guid}/open")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> OpenSetup(Guid id, CancellationToken cancellationToken) =>
        Respond(await setupCommands.OpenSetup(id, cancellationToken));

    [HttpPost("setups/{id:guid}/close")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> CloseSetup(Guid id, CancellationToken cancellationToken) =>
        Respond(await setupCommands.CloseSetup(id, cancellationToken));

    [HttpDelete("setups/{id:guid}")]
    [Authorize(Roles = AdminRoles)]
    public async Task<ActionResult> DeleteSetup(Guid id, CancellationToken cancellationToken) =>
        Respond(await setupCommands.DeleteSetup(id, cancellationToken));

    // ── Student: Evaluate courses ────────────────────────────────────

    [HttpGet("my-tasks")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyTasks(CancellationToken cancellationToken) =>
        Respond(await evaluationQueries.GetMyTasks(cancellationToken));

    [HttpGet("tasks/{teachingTaskId:guid}/form")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetEvaluationForm(
        Guid teachingTaskId,
        CancellationToken cancellationToken) =>
        Respond(await evaluationQueries.GetEvaluationForm(teachingTaskId, cancellationToken));

    [HttpPost("tasks/{teachingTaskId:guid}/submit")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> SubmitEvaluation(
        Guid teachingTaskId,
        SubmitEvaluationRequest request,
        CancellationToken cancellationToken) =>
        Respond(await studentEvaluationCommands.SubmitEvaluation(teachingTaskId, request, cancellationToken));

    // ── Teacher / Staff: View results ─────────────────────────────────

    [HttpGet("my-results")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyResults(CancellationToken cancellationToken) =>
        Respond(await evaluationResults.GetMyResults(cancellationToken));

    [HttpGet("setups/{id:guid}/results")]
    [Authorize(Roles = StaffRoles)]
    public async Task<ActionResult> GetSetupResults(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await evaluationResults.GetSetupResults(id, cancellationToken));

    // ── Teaching quality closed loop: observation → plan → review ───

    [HttpGet("closure/tasks")]
    [Authorize(Roles = StaffRoles)]
    public async Task<ActionResult> GetClosureTasks([FromQuery] Guid? termId, CancellationToken cancellationToken) =>
        Respond(await improvementQueries.GetClosureTasks(termId, cancellationToken));

    [HttpPost("closure/observations")]
    [Authorize(Roles = StaffRoles)]
    public async Task<ActionResult> SubmitObservation(
        TeachingObservationRequest request, CancellationToken cancellationToken) =>
        Respond(await improvementCommands.SubmitObservation(request, cancellationToken));

    [HttpGet("closure/my-plans")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyImprovementPlans(CancellationToken cancellationToken) =>
        Respond(await improvementQueries.GetMyImprovementPlans(cancellationToken));

    [HttpPost("closure/plans")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> CreateImprovementPlan(TeachingImprovementPlanRequest request, CancellationToken cancellationToken) =>
        Respond(await improvementCommands.CreateImprovementPlan(request, cancellationToken));

    [HttpPost("closure/plans/{id:guid}/complete")]
    [Authorize(Roles = SystemRoles.Teacher)]
    [ApprovalWindow("TeachingImprovement")]
    public async Task<ActionResult> CompleteImprovementPlan(Guid id, CancellationToken cancellationToken) =>
        Respond(await improvementCommands.CompleteImprovementPlan(id, cancellationToken));

    [HttpGet("closure/tracking")]
    [Authorize(Roles = AdminRoles + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult> GetClosureTracking([FromQuery] Guid? termId, CancellationToken cancellationToken) =>
        Respond(await improvementQueries.GetClosureTracking(termId, cancellationToken));

    [HttpPost("closure/plans/{id:guid}/review")]
    [Authorize(Roles = AdminRoles + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Leader)]
    public async Task<ActionResult> ReviewImprovementPlan(Guid id, TeachingImprovementReviewRequest request, CancellationToken cancellationToken) =>
        Respond(await improvementCommands.ReviewImprovementPlan(id, request, cancellationToken));

    private ActionResult Respond(EvaluationResult result) => result switch
    {
        EvaluationResult.Data data => Ok(data.Value),
        EvaluationResult.Created created => Created(string.Empty, new { created.Id }),
        EvaluationResult.Saved => NoContent(),
        EvaluationResult.Invalid invalid => ValidationProblem(invalid.Detail),
        EvaluationResult.Missing { Detail: null } => NotFound(),
        EvaluationResult.Missing missing => NotFound(missing.Detail),
        EvaluationResult.Denied => Forbid(),
        EvaluationResult.Conflict conflict => Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("Evaluations.Messages.OperationFailed"),
            Detail = conflict.Detail,
            Status = StatusCodes.Status409Conflict
        }),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };
}
