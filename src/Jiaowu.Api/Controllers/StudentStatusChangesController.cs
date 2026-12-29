using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Infrastructure.Academic;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using Jiaowu.Api.Modules.StudentStatusChanges.Application;
using Jiaowu.Api.Modules.StudentStatusChanges.Application.Queries;
using Jiaowu.Api.Modules.StudentStatusChanges.Application.Commands;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/student-status-changes")]
public sealed class StudentStatusChangesController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<StudentStatusChangePage>> Get(
        int page = 1,
        int pageSize = 20,
        CancellationToken token = default) =>
        Map(await new StatusQueries(db, currentUserDataScope).Get(page, pageSize, token));

    [HttpGet("options")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetOptions(CancellationToken token) =>
        Map(await new StatusQueries(db, currentUserDataScope).GetOptions(token));

    [HttpGet("students/search")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> SearchStudents(string? keyword, CancellationToken token) =>
        Map(await new StatusQueries(db, currentUserDataScope).SearchStudents(keyword, token));

    [HttpGet("discharge-deadlines")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetDischargeDeadlines(CancellationToken token) =>
        Map(await new StatusQueries(db, currentUserDataScope).GetDischargeDeadlines(token));

    [HttpGet("students/{studentId:guid}/options")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetStudentOptions(Guid studentId, CancellationToken token) =>
        Map(await new StatusQueries(db, currentUserDataScope).GetStudentOptions(studentId, token));

    [HttpGet("discharge-reports")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyDischargeReports(CancellationToken token) =>
        Map(await new StatusQueries(db, currentUserDataScope).GetMyDischargeReports(token));

    [HttpGet("students/{studentId:guid}/discharge-reports")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetStudentDischargeReports(Guid studentId, CancellationToken token) =>
        Map(await new StatusQueries(db, currentUserDataScope).GetStudentDischargeReports(studentId, token));

    [HttpPost("discharge-reports")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> ReportMyDischarge(StudentDischargeReportRequest request, CancellationToken token) =>
        Map(await new DischargeCommands(db, currentUserDataScope).ReportMyDischarge(request, token));

    [HttpPost("students/{studentId:guid}/discharge-reports")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> ReportStudentDischarge(Guid studentId, StudentDischargeReportRequest request, CancellationToken token) =>
        Map(await new DischargeCommands(db, currentUserDataScope).ReportStudentDischarge(studentId, request, token));

    [HttpGet("{id:guid}/course-impact")]
    public async Task<ActionResult> GetCourseImpact(Guid id, CancellationToken token) =>
        Map(await new EffectQueries(db, currentUserDataScope).GetCourseImpact(id, token));

    [HttpGet("{id:guid}/archived-grades")]
    public async Task<ActionResult> GetArchivedGrades(Guid id, CancellationToken token) =>
        Map(await new EffectQueries(db, currentUserDataScope).GetArchivedGrades(id, token));

    [HttpGet("{id:guid}/experiment-effects")]
    public async Task<ActionResult> GetExperimentEffects(Guid id, CancellationToken token) =>
        Map(await new EffectQueries(db, currentUserDataScope).GetExperimentEffects(id, token));

    [HttpGet("{id:guid}/experiment-follow-up")]
    public async Task<ActionResult> GetExperimentFollowUp(Guid id, CancellationToken token) =>
        Map(await new EffectQueries(db, currentUserDataScope).GetExperimentFollowUp(id, token));

    [HttpPost("{id:guid}/experiment-follow-up/{bookingId:guid}/cancel")]
    [Authorize(Roles = SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> CancelFollowUpExperiment(Guid id, Guid bookingId, StudentExperimentCancellationRequest request, CancellationToken token) =>
        Map(await new ExperimentCommands(db, currentUserDataScope).CancelFollowUpExperiment(id, bookingId, request, token));

    [HttpPost]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("StudentStatusChange")]
    public async Task<ActionResult> Create(
        StudentStatusChangeRequest request,
        CancellationToken token) =>
        Map(await new ApplicationCommands(db, currentUserDataScope).Create(request, token));

    [HttpPost("students/{studentId:guid}")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    [ApprovalWindow("StudentStatusChange")]
    public async Task<ActionResult> CreateForStudent(Guid studentId, StudentStatusChangeRequest request, CancellationToken token) =>
        Map(await new ApplicationCommands(db, currentUserDataScope).CreateForStudent(studentId, request, token));

    [HttpPost("students/{studentId:guid}/data-correction")]
    [Authorize(Roles = SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> CorrectUnlinkedStudent(Guid studentId, StudentStatusCorrectionRequest request, CancellationToken token) =>
        Map(await new CorrectionCommands(db, currentUserDataScope).CorrectUnlinkedStudent(studentId, request, token));

    [HttpPost("{id:guid}/review")]
    public async Task<ActionResult> Review(
        Guid id,
        StudentStatusReviewRequest request,
        CancellationToken token) =>
        Map(await new ReviewCommands(db, currentUserDataScope, new StatusReviewEffects(db)).Review(id, request, token));

    [HttpPost("{id:guid}/receiving-college-review")]
    [Authorize(Roles = SystemRoles.CollegeAdmin)]
    public async Task<ActionResult> ReviewReceivingCollege(Guid id, StudentStatusReviewRequest request, CancellationToken token) =>
        Map(await new ReviewCommands(db, currentUserDataScope, new StatusReviewEffects(db)).ReviewReceivingCollege(id, request, token));

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Cancel(Guid id, CancellationToken token) =>
        Map(await new ApplicationCommands(db, currentUserDataScope).Cancel(id, token));

    private ActionResult Map(StatusResult result) => result switch
    {
        StatusResult.Data data => Ok(data.Value),
        StatusResult.Created created => Created(string.Empty, created.Value),
        StatusResult.Invalid invalid => ValidationProblem(invalid.Detail),
        StatusResult.InvalidReview review => BadRequest(new ProblemDetails
        {
            Title = review.Title,
            Detail = review.Detail,
            Status = StatusCodes.Status400BadRequest
        }),
        StatusResult.Blocked blocked => ConflictProblem(blocked.Detail),
        StatusResult.Missing => NotFound(),
        StatusResult.Denied => Forbid(),
        StatusResult.Saved => NoContent(),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "StudentStatusChanges.Errors.Title"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);

}
