using Jiaowu.Api.Modules.Teaching.Contracts;
using Jiaowu.Api.Modules.Teaching.Application.Commands;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ReadRoles)]
[Route("api/course-groups")]
public sealed class CourseGroupsController(AppDbContext db) : ControllerBase
{
    private const string ReadRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;
    private const string ManageRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    [HttpGet]
    public async Task<ActionResult> GetAll(CancellationToken cancellationToken)
    {
        var groups = await db.CourseGroups.AsNoTracking()
            .OrderBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.Description,
                CourseCount = x.Courses.Count,
                Courses = x.Courses.OrderBy(item => item.Course!.Code).Select(item => new
                {
                    item.Id,
                    item.CourseId,
                    CourseCode = item.Course!.Code,
                    CourseName = item.Course.Name,
                    item.Course.Credits,
                    item.Course.TotalHours,
                    item.Course.Nature,
                    item.RecommendedSemester
                })
            })
            .ToListAsync(cancellationToken);
        return Ok(groups);
    }

    private CourseGroupCommands Commands => new(db);

    private ActionResult Respond(GroupChange result) => result switch
    {
        GroupChange.Created(var id) => Created(string.Empty, new { id }),
        GroupChange.Saved => NoContent(),
        GroupChange.Missing => NotFound(),
        GroupChange.Invalid error => ValidationProblem(error.Detail),
        GroupChange.Duplicate => ConflictProblem(SharedResourceText.Get("CourseGroups.Messages.DuplicateGroupCodeOrCourse")),
        _ => throw new InvalidOperationException()
    };

    [HttpPost]
    [Authorize(Roles = ManageRoles)]
    public async Task<ActionResult> Create(
        CourseGroupRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.CreateAsync(request, cancellationToken));

    [HttpPut("{id:guid}")]
    [Authorize(Roles = ManageRoles)]
    public async Task<ActionResult> Update(
        Guid id,
        CourseGroupRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.UpdateAsync(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = ManageRoles)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        Respond(await Commands.DeleteAsync(id, cancellationToken));

    [HttpPost("{id:guid}/courses")]
    [Authorize(Roles = ManageRoles)]
    public async Task<ActionResult> AddCourse(
        Guid id,
        CourseGroupCourseRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.AddCourseAsync(id, request, cancellationToken));

    [HttpPut("{id:guid}/courses/{courseId:guid}")]
    [Authorize(Roles = ManageRoles)]
    public async Task<ActionResult> UpdateCourse(
        Guid id,
        Guid courseId,
        CourseGroupCourseSemesterRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.UpdateCourseAsync(id, courseId, request, cancellationToken));

    [HttpDelete("{id:guid}/courses/{courseId:guid}")]
    [Authorize(Roles = ManageRoles)]
    public async Task<ActionResult> RemoveCourse(
        Guid id,
        Guid courseId,
        CancellationToken cancellationToken) =>
        Respond(await Commands.RemoveCourseAsync(id, courseId, cancellationToken));

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(null, "Errors.OperationFailed.Title"), Detail = detail, Status = StatusCodes.Status409Conflict
    });
}
