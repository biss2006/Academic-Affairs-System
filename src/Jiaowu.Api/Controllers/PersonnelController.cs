using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Modules.Personnel.Application;
using Jiaowu.Api.Modules.Personnel.Application.Queries;
using Jiaowu.Api.Modules.Personnel.Application.Commands;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ReadRoles)]
[Route("api/personnel")]
public sealed class PersonnelController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    UserManager<ApplicationUser> userManager,
    IAppCache cache) : ControllerBase
{
    private const string ReadRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Counselor + "," +
        SystemRoles.Teacher + "," +
        SystemRoles.Student;

    private const string WriteRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private readonly PersonnelQueries queries = new(db, currentUserDataScope);
    private readonly PersonnelCommands commands = new(db, currentUserDataScope, userManager, cache);

    [HttpGet("teachers")]
    public async Task<ActionResult<PagedResult<object>>> GetTeachers(
        [FromQuery] PersonnelQuery query,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetTeachers(query, cancellationToken));

    [HttpPost("teachers")]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> CreateTeacher(
        TeacherRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.CreateTeacher(request, cancellationToken));

    [HttpPut("teachers/{id:guid}")]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> UpdateTeacher(
        Guid id,
        TeacherRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.UpdateTeacher(id, request, cancellationToken));

    [HttpDelete("teachers/{id:guid}")]
    [Authorize(Roles = WriteRoles)]
    public async Task<IActionResult> DeleteTeacher(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.DeleteTeacher(id, cancellationToken));

    [HttpPost("teachers/{id:guid}/activate-account")]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> ActivateTeacherAccount(
        Guid id,
        TeacherAccountActivationRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.ActivateTeacherAccount(id, request, cancellationToken));

    [HttpGet("students")]
    public async Task<ActionResult<PagedResult<object>>> GetStudents(
        [FromQuery] PersonnelQuery query,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetStudents(query, cancellationToken));

    [HttpGet("students/current-courses")]
    public async Task<ActionResult> GetStudentCurrentCourses(
        [FromQuery] Guid[] studentIds,
        CancellationToken cancellationToken) =>
        Ok(await queries.GetStudentCurrentCourses(studentIds, cancellationToken));

    [HttpPost("students")]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> CreateStudent(
        StudentRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.CreateStudent(request, cancellationToken));

    [HttpPut("students/{id:guid}")]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> UpdateStudent(
        Guid id,
        StudentRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.UpdateStudent(id, request, cancellationToken));

    [HttpDelete("students/{id:guid}")]
    [Authorize(Roles = WriteRoles)]
    public async Task<IActionResult> DeleteStudent(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.DeleteStudent(id, cancellationToken));

    private ActionResult Respond(PeopleResult result) => result.Status switch
    {
        PeopleStatus.Found => Ok(result.Value),
        PeopleStatus.Created when result.Value is Guid id => Created(string.Empty, new { id }),
        PeopleStatus.Saved => NoContent(),
        PeopleStatus.Missing => NotFound(),
        PeopleStatus.Forbidden => Forbid(),
        PeopleStatus.Invalid => ValidationProblem(detail: result.Detail),
        PeopleStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        PeopleStatus.IdentityError when result.Value is IdentityResult error => IdentityValidationProblem(error),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(null, "Errors.OperationFailed.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private ActionResult IdentityValidationProblem(IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(error.Code, error.Description);
        return ValidationProblem(ModelState);
    }
}
