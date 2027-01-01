using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Modules.BaseData.Application;
using Jiaowu.Api.Modules.BaseData.Application.Queries;
using Jiaowu.Api.Modules.BaseData.Application.Commands;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/base-data")]
public sealed class BaseDataController(AppDbContext db, IAppCache cache,
    ICurrentUserDataScope? currentUserDataScope = null,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string Administrators =
        $"{SystemRoles.SuperAdmin},{SystemRoles.AcademicAdmin}";

    private readonly CatalogQueries queries = new(db, cache);
    private CatalogCommands Commands => new(db, cache,
        currentUserDataScope ?? new CurrentUserDataScope(new HttpContextAccessor { HttpContext = HttpContext }));

    [HttpGet("campuses")]
    public async Task<ActionResult<IReadOnlyCollection<Campus>>> GetCampuses(
        CancellationToken cancellationToken) =>
        new(await queries.GetCampuses(cancellationToken));

    [HttpPost("campuses")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<Campus>> CreateCampus(
        CatalogRequest request,
        CancellationToken cancellationToken) =>
        Respond<Campus>(await Commands.CreateCampus(request, cancellationToken), nameof(GetCampuses));

    [HttpPut("campuses/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<Campus>> UpdateCampus(
        Guid id,
        CatalogRequest request,
        CancellationToken cancellationToken) =>
        Respond<Campus>(await Commands.UpdateCampus(id, request, cancellationToken));

    [HttpGet("colleges")]
    public async Task<ActionResult<object>> GetColleges(CancellationToken cancellationToken) =>
        RespondQuery(await queries.GetColleges(cancellationToken));

    [HttpPost("colleges")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<College>> CreateCollege(
        CollegeRequest request,
        CancellationToken cancellationToken) =>
        Respond<College>(await Commands.CreateCollege(request, cancellationToken), nameof(GetColleges));

    [HttpPut("colleges/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<College>> UpdateCollege(
        Guid id,
        CollegeRequest request,
        CancellationToken cancellationToken) =>
        Respond<College>(await Commands.UpdateCollege(id, request, cancellationToken));

    [HttpGet("majors")]
    public async Task<ActionResult<object>> GetMajors(CancellationToken cancellationToken) =>
        RespondQuery(await queries.GetMajors(cancellationToken));

    [HttpGet("course-categories")]
    public async Task<ActionResult<IReadOnlyCollection<CourseCategory>>> GetCourseCategories(
        CancellationToken cancellationToken) =>
        new(await queries.GetCourseCategories(cancellationToken));

    [HttpPost("course-categories")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<CourseCategory>> CreateCourseCategory(
        CatalogRequest request,
        CancellationToken cancellationToken) =>
        Respond<CourseCategory>(await Commands.CreateCourseCategory(request, cancellationToken), nameof(GetCourseCategories));

    [HttpPut("course-categories/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<CourseCategory>> UpdateCourseCategory(
        Guid id,
        CatalogRequest request,
        CancellationToken cancellationToken) =>
        Respond<CourseCategory>(await Commands.UpdateCourseCategory(id, request, cancellationToken));

    [HttpPost("majors")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<Major>> CreateMajor(
        MajorRequest request,
        CancellationToken cancellationToken) =>
        Respond<Major>(await Commands.CreateMajor(request, cancellationToken), nameof(GetMajors));

    [HttpPut("majors/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<Major>> UpdateMajor(
        Guid id,
        MajorRequest request,
        CancellationToken cancellationToken) =>
        Respond<Major>(await Commands.UpdateMajor(id, request, cancellationToken));

    [HttpGet("classes")]
    public async Task<ActionResult<object>> GetClasses(
        int? page,
        int? pageSize,
        string? keyword,
        Guid? collegeId,
        Guid? majorId,
        int? grade,
        bool? isEnabled,
        CancellationToken cancellationToken) =>
        RespondQuery(await queries.GetClasses(page, pageSize, keyword, collegeId, majorId, grade, isEnabled, cancellationToken));

    [HttpGet("counselors")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<object>> GetCounselors(CancellationToken cancellationToken) =>
        RespondQuery(await queries.GetCounselors(cancellationToken));

    [HttpPost("classes")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<AdministrativeClass>> CreateClass(
        ClassRequest request,
        CancellationToken cancellationToken) =>
        Respond<AdministrativeClass>(await Commands.CreateClass(request, cancellationToken), nameof(GetClasses));

    [HttpPut("classes/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<AdministrativeClass>> UpdateClass(
        Guid id,
        ClassRequest request,
        CancellationToken cancellationToken) =>
        Respond<AdministrativeClass>(await Commands.UpdateClass(id, request, cancellationToken));

    [HttpGet("terms")]
    public async Task<ActionResult<IReadOnlyCollection<AcademicTerm>>> GetTerms(
        CancellationToken cancellationToken) =>
        new(await queries.GetTerms(cancellationToken));

    [HttpPost("terms")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<AcademicTerm>> CreateTerm(
        TermRequest request,
        CancellationToken cancellationToken) =>
        Respond<AcademicTerm>(await Commands.CreateTerm(request, cancellationToken), nameof(GetTerms));

    [HttpPut("terms/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<AcademicTerm>> UpdateTerm(
        Guid id,
        TermRequest request,
        CancellationToken cancellationToken) =>
        Respond<AcademicTerm>(await Commands.UpdateTerm(id, request, cancellationToken));

    [HttpPost("terms/{id:guid}/set-current")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<AcademicTerm>> SetCurrentTerm(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond<AcademicTerm>(await Commands.SetCurrentTerm(id, cancellationToken));

    [HttpPost("terms/{id:guid}/archive")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<AcademicTerm>> ArchiveTerm(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond<AcademicTerm>(await Commands.ArchiveTerm(id, cancellationToken));

    [HttpPost("terms/{id:guid}/unarchive")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<AcademicTerm>> UnarchiveTerm(Guid id, CancellationToken cancellationToken) =>
        Respond<AcademicTerm>(await Commands.UnarchiveTerm(id, cancellationToken));

    [HttpGet("classrooms")]
    public async Task<ActionResult<object>> GetClassrooms(
        int? page,
        int? pageSize,
        string? keyword,
        Guid? campusId,
        Guid? buildingId,
        int? minimumCapacity,
        TeachingVenueNature? teachingVenueNature,
        bool? isEnabled,
        CancellationToken cancellationToken) =>
        RespondQuery(await queries.GetClassrooms(page, pageSize, keyword, campusId, buildingId, minimumCapacity, teachingVenueNature, isEnabled, cancellationToken));

    [HttpGet("buildings")]
    public async Task<ActionResult<object>> GetBuildings(CancellationToken cancellationToken) =>
        RespondQuery(await queries.GetBuildings(cancellationToken));

    [HttpPost("buildings")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<Building>> CreateBuilding(
        BuildingRequest request,
        CancellationToken cancellationToken) =>
        Respond<Building>(await Commands.CreateBuilding(request, cancellationToken), nameof(GetBuildings));

    [HttpPost("classrooms")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<Classroom>> CreateClassroom(
        ClassroomRequest request,
        CancellationToken cancellationToken) =>
        Respond<Classroom>(await Commands.CreateClassroom(request, cancellationToken), nameof(GetClassrooms));

    [HttpPut("classrooms/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<ActionResult<Classroom>> UpdateClassroom(
        Guid id,
        ClassroomRequest request,
        CancellationToken cancellationToken) =>
        Respond<Classroom>(await Commands.UpdateClassroom(id, request, cancellationToken));

    [HttpDelete("{kind}/{id:guid}")]
    [Authorize(Roles = Administrators)]
    public async Task<IActionResult> Delete(
        string kind,
        Guid id,
        CancellationToken cancellationToken) =>
        ErrorOrNoContent(await Commands.Delete(kind, id, cancellationToken));

    private ActionResult<object> RespondQuery(CatalogResult result) =>
        result.Status == CatalogStatus.Found ? Ok(result.Value) : ErrorOrNoContent(result);

    private ActionResult<T> Respond<T>(CatalogResult result, string? action = null) where T : EntityBase
    {
        if (result.Status == CatalogStatus.Found && result.Value is T entity) return entity;
        if (result.Status == CatalogStatus.Created && result.Value is T created && action is not null)
            return CreatedAtAction(action, new { id = created.Id }, created);
        return ErrorOrNoContent(result);
    }

    private ActionResult ErrorOrNoContent(CatalogResult result)
    {
        switch (result.Status)
        {
            case CatalogStatus.Saved: return NoContent();
            case CatalogStatus.Missing: return NotFound();
            case CatalogStatus.Invalid: return ValidationProblem(detail: result.Detail);
            case CatalogStatus.Duplicate:
                ModelState.AddModelError("code", SharedResourceText.Get("BaseData.Import.CodeOrReferenceInvalid"));
                return ValidationProblem(ModelState);
            case CatalogStatus.Conflict when result.Detail is { } detail: return ConflictProblem(detail);
            case CatalogStatus.Referenced:
                return Conflict(new ProblemDetails
                {
                    Title = SharedResourceText.Get(localizer, "BaseData.Delete.Title"),
                    Detail = SharedResourceText.Get(localizer, "BaseData.Delete.HasReferences"),
                    Status = StatusCodes.Status409Conflict
                });
            default: throw new InvalidOperationException();
        }
    }

    private ObjectResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "BaseData.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
