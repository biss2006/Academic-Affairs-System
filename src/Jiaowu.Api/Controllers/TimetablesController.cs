using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Timetables.Application.Queries;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/timetables")]
public sealed partial class TimetablesController(
    AppDbContext db,
    TimetableDataService timetableDataService,
    PersonalCalendarService personalCalendarService,
    IAppCache cache,
    OfficialDocumentOptions officialDocumentOptions,
    BrandingOptions brandingOptions) : ControllerBase
{
    private PublishedTimetableQueries Published => new(db, timetableDataService, cache);
    private PersonalTimetableQueries Personal => new(db, timetableDataService);

    [HttpGet("options")]
    [AllowAnonymous]
    public async Task<ActionResult> GetOptions(CancellationToken cancellationToken) =>
        Ok(await Published.OptionsAsync(cancellationToken));

    [HttpGet("classes/{classId:guid}")]
    [AllowAnonymous]
    public Task<ActionResult> GetClassTimetable(
        Guid classId,
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        PublishedClassAsync(classId, academicTermId, cancellationToken);

    private async Task<ActionResult> PublishedClassAsync(Guid classId, Guid? academicTermId, CancellationToken cancellationToken)
    {
        var result = await Published.GetPublishedTimetableAsync(
            TimetableResourceType.Class, classId, academicTermId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("my-class")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyClass(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        var administrativeClassId = await Personal.ClassIdAsync(userId, cancellationToken);
        if (!administrativeClassId.HasValue)
        {
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("Timetables.Messages.RecordNotLinked"),
                Detail = SharedResourceText.Get("Timetables.Messages.StudentRecordNotLinked"),
                Status = StatusCodes.Status409Conflict
            });
        }

        return Ok(new { AdministrativeClassId = administrativeClassId.Value });
    }

    [HttpGet("teachers/{teacherId:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult> GetTeacherTimetable(
        Guid teacherId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await Published.GetPublishedTimetableAsync(
            TimetableResourceType.Teacher,
            teacherId,
            academicTermId,
            cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("teachers/{teacherId:guid}/export.xlsx")]
    [AllowAnonymous]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportTeacherTimetable(
        Guid teacherId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await Published.GetPublishedTimetableAsync(
            TimetableResourceType.Teacher,
            teacherId,
            academicTermId,
            cancellationToken);
        if (result is null) return NotFound();
        return ExcelFile(result);
    }

    [HttpGet("teachers/{teacherId:guid}/export.pdf")]
    [AllowAnonymous]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf")]
    public async Task<ActionResult> ExportTeacherTimetablePdf(
        Guid teacherId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await Published.GetPublishedTimetableAsync(
            TimetableResourceType.Teacher,
            teacherId,
            academicTermId,
            cancellationToken);
        return result is null ? NotFound() : PdfFile(result);
    }

    [HttpGet("classes/{classId:guid}/export.xlsx")]
    [AllowAnonymous]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportClassTimetable(
        Guid classId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await Published.GetPublishedTimetableAsync(
            TimetableResourceType.Class,
            classId,
            academicTermId,
            cancellationToken);
        if (result is null) return NotFound();
        return ExcelFile(result);
    }

    [HttpGet("classes/{classId:guid}/export.pdf")]
    [AllowAnonymous]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf")]
    public async Task<ActionResult> ExportClassTimetablePdf(
        Guid classId,
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var result = await Published.GetPublishedTimetableAsync(
            TimetableResourceType.Class,
            classId,
            academicTermId,
            cancellationToken);
        return result is null ? NotFound() : PdfFile(result);
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyTimetable(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        var (linked, data) = await Personal.LoadAsync(userId, academicTermId, cancellationToken);
        if (linked) return data is null ? NotFound() : Ok(data);
        return Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("Timetables.Messages.RecordNotLinked"),
            Detail = SharedResourceText.Get("Timetables.Messages.TeacherOrStudentNotLinked"),
            Status = StatusCodes.Status409Conflict
        });
    }

    [HttpGet("mine/export.xlsx")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportMyTimetable(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        var (_, data) = await Personal.LoadAsync(userId, academicTermId, cancellationToken);
        return data is null ? NotFound() : ExcelFile(data);
    }

    [HttpGet("mine/export.pdf")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf")]
    public async Task<ActionResult> ExportMyTimetablePdf(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();
        var (_, data) = await Personal.LoadAsync(userId, academicTermId, cancellationToken);
        return data is null ? NotFound() : PdfFile(data);
    }

    private ActionResult ExcelFile(TimetableData result)
    {
        var bytes = TimetableExcelExporter.Create(result);
        var fileName = DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.Timetable"), ".xlsx", result.Subject.Name, result.Term.Name);
        return File(bytes, ExcelWorkbookHelper.ContentType, fileName);
    }

    private ActionResult PdfFile(TimetableData result)
    {
        var fileName = DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.Timetable"), ".pdf", result.Subject.Name, result.Term.Name);
        return File(
            TimetablePdfExporter.Create(result, brandingOptions.ShortName, officialDocumentOptions.FontPath),
            "application/pdf",
            fileName);
    }
}
