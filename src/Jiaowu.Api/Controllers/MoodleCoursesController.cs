using Jiaowu.Api.Modules.Teaching.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.Teacher)]
[Route("api/moodle-courses")]
public sealed class MoodleCoursesController(AppDbContext db, ICurrentUserDataScope scope, MoodleCourseClient moodle) : ControllerBase
{
    [HttpGet("availability")]
    public ActionResult Availability() => Ok(new { available = moodle.IsConfigured, teacherSync = moodle.CanSyncTeachers, studentSync = moodle.CanSyncStudents });

    [HttpGet("category-mappings")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> GetCategoryMappings(CancellationToken ct) =>
        Ok(await db.MoodleCategoryMappings.AsNoTracking().OrderBy(x => x.CollegeId).ThenBy(x => x.AcademicTermId)
            .Select(x => new { x.Id, x.CollegeId, x.AcademicTermId, x.MoodleCategoryId }).ToListAsync(ct));

    private MoodleCommands Commands => new(db, scope, moodle);

    private ActionResult Respond(MoodleResult result) => result switch
    {
        MoodleResult.Missing => NotFound(),
        MoodleResult.Denied => Forbid(),
        MoodleResult.Saved => NoContent(),
        MoodleResult.Invalid error => BadRequest(new ProblemDetails { Detail = error.Detail, Status = 400 }),
        MoodleResult.Conflict error => Conflict(new ProblemDetails { Detail = error.Detail, Status = 409 }),
        MoodleResult.RemoteFailure error => StatusCode(502,
            new ProblemDetails { Title = error.Title, Detail = error.Detail, Status = 502 }),
        MoodleResult.Linked link => Ok(new { url = link.Url }),
        MoodleResult.Enrolled enrollment => Ok(new { count = enrollment.Count }),
        _ => throw new InvalidOperationException()
    };

    [HttpPut("category-mappings")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> SetCategoryMapping(MoodleCategoryMappingRequest request, CancellationToken ct) =>
        Respond(await Commands.SetCategoryMappingAsync(request.CollegeId, request.AcademicTermId, request.MoodleCategoryId, ct));

    [HttpDelete("category-mappings/{id:guid}")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
    public async Task<ActionResult> DeleteCategoryMapping(Guid id, CancellationToken ct) =>
        Respond(await Commands.DeleteCategoryMappingAsync(id, ct));

    [HttpPost("teaching-tasks/{id:guid}/students")]
    public async Task<ActionResult> SyncStudents(Guid id, CancellationToken ct) =>
        Respond(await Commands.SyncStudentsAsync(id, ct));

    [HttpPost("teaching-tasks/{id:guid}/teachers")]
    public async Task<ActionResult> SyncTeachers(Guid id, CancellationToken ct) =>
        Respond(await Commands.SyncTeachersAsync(id, ct));

    [HttpPost("teaching-tasks/{id:guid}")]
    public async Task<ActionResult> Create(Guid id, CancellationToken ct) =>
        Respond(await Commands.CreateAsync(id, ct));

    [HttpPost("teaching-tasks/{id:guid}/copy")]
    public async Task<ActionResult> Copy(Guid id, MoodleCopyRequest request, CancellationToken ct) =>
        Respond(await Commands.CopyAsync(id, request.TemplateId, ct));
}

public sealed record MoodleCopyRequest(long TemplateId);
public sealed record MoodleCategoryMappingRequest(Guid CollegeId, Guid AcademicTermId, int MoodleCategoryId);
