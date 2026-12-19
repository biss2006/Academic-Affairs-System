using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Experiments.Application;
using Jiaowu.Api.Modules.Experiments.Application.Commands;
using Jiaowu.Api.Modules.Experiments.Application.Queries;
using Jiaowu.Api.Modules.Experiments.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/experiments")]
public sealed class ExperimentsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    ClassroomReservationAvailabilityService classroomAvailability,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Managers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Teacher;

    private ExperimentAccess Access => new(db, currentUserDataScope.Current);
    private ProjectQueries Projects => new(db, Access);
    private RosterQueries Rosters => new(db, Access);
    private ProjectCommands ProjectWrites => new(db, Access, localizer);
    private SessionCommands Sessions => new(db, Access, classroomAvailability, localizer);
    private BookingCommands Bookings => new(db, Access, localizer);

    private ActionResult Respond(ExperimentResult result) => result.Status switch
    {
        ExperimentStatus.Found => Ok(result.Value),
        ExperimentStatus.Created => Created(string.Empty, result.Value),
        ExperimentStatus.Queued => Accepted(result.Value),
        ExperimentStatus.Updated => NoContent(),
        ExperimentStatus.Missing => NotFound(),
        ExperimentStatus.Forbidden => Forbid(),
        ExperimentStatus.Invalid when result.Detail is { } detail => base.ValidationProblem(detail: detail),
        ExperimentStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    [HttpGet("options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetOptions(
        Guid? academicTermId,
        Guid? offeringCollegeId,
        string? courseKeyword,
        CancellationToken cancellationToken) =>
        Respond(await Projects.GetOptions(academicTermId, offeringCollegeId, courseKeyword, cancellationToken));

    [HttpGet("management")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetManagementProjects(
        Guid? academicTermId,
        ExperimentArrangementMode? arrangementMode,
        ExperimentProjectStatus? status,
        Guid? offeringCollegeId,
        string? courseKeyword,
        string? classKeyword,
        string? teacherKeyword,
        string? taskKeyword,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 20) =>
        Respond(await Projects.GetManagementProjects(
            academicTermId, arrangementMode, status, offeringCollegeId, courseKeyword, classKeyword,
            teacherKeyword, taskKeyword, cancellationToken, page, pageSize));

    [HttpGet("student")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetStudentProjects(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Respond(await Projects.GetStudentProjects(academicTermId, cancellationToken));

    [HttpPost]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateProject(
        ExperimentProjectRequest request,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.CreateProject(request, cancellationToken));

    [HttpPost("batch")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateProjects(
        ExperimentProjectBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.CreateProjects(request, cancellationToken));

    [HttpPut("{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateProject(
        Guid id,
        ExperimentProjectRequest request,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.UpdateProject(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteProject(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.DeleteProject(id, cancellationToken));

    [HttpPut("{id:guid}/published-details")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CorrectPublishedProjectDetails(
        Guid id,
        PublishedExperimentProjectCorrectionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.CorrectPublishedProjectDetails(id, request, cancellationToken));

    [HttpPut("batch/names")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateProjectNames(
        ExperimentProjectBatchNamesRequest request,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.UpdateProjectNames(request, cancellationToken));

    [HttpDelete("batch")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DeleteProjects(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.DeleteProjects(request, cancellationToken));

    [HttpPost("{id:guid}/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> PublishProject(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.PublishProject(id, cancellationToken));

    [HttpPost("batch/publish")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> PublishProjects(
        ExperimentProjectBulkRequest request,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.PublishProjects(request, cancellationToken));

    [HttpGet("batch/publish-jobs/{jobId:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetPublishJob(Guid jobId, CancellationToken cancellationToken) =>
        Respond(await Projects.GetPublishJob(jobId, cancellationToken));

    [HttpPost("{id:guid}/close")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CloseProject(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await ProjectWrites.CloseProject(id, cancellationToken));

    [HttpPost("{projectId:guid}/sessions")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateSession(
        Guid projectId,
        ExperimentSessionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Sessions.CreateSession(projectId, request, cancellationToken));

    [HttpPost("sessions/batch")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateSessions(
        ExperimentSessionBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Sessions.CreateSessions(request, cancellationToken));

    [HttpDelete("sessions/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CancelSession(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Sessions.CancelSession(id, cancellationToken));

    [HttpGet("sessions/{id:guid}/participants")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetParticipants(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Rosters.GetParticipants(id, cancellationToken));

    [HttpGet("sessions/{id:guid}/eligible-students")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetProxyBookingStudents(
        Guid id,
        string? keyword,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 20) =>
        Respond(await Rosters.GetProxyBookingStudents(id, keyword, cancellationToken, page, pageSize));

    [HttpPost("sessions/{id:guid}/proxy-bookings")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateProxyBooking(
        Guid id,
        ProxyExperimentBookingRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Bookings.CreateProxyBooking(id, request, cancellationToken));

    [HttpPost("sessions/{id:guid}/proxy-bookings/batch")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateProxyBookings(
        Guid id,
        ProxyExperimentBookingBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Bookings.CreateProxyBookings(id, request, cancellationToken));

    [HttpPost("sessions/{id:guid}/book")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Book(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Bookings.Book(id, cancellationToken));

    [HttpDelete("bookings/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> CancelBooking(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await Bookings.CancelBooking(id, cancellationToken));

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "Experiments.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
