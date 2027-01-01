using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Timetables.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ManagementRoles)]
[Route("api/timetables/management")]
public sealed class TimetableManagementController(
    AppDbContext db,
    TimetableDataService timetableDataService,
    ICurrentUserDataScope currentUserDataScope,
    OfficialDocumentOptions officialDocumentOptions,
    BrandingOptions brandingOptions) : ControllerBase
{
    private const string ManagementRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Leader;

    private ManagementOptionsQuery Options => new(db, currentUserDataScope.Current);
    private ManagedTimetableQuery Managed => new(timetableDataService, currentUserDataScope.Current);

    [HttpGet("options")]
    public async Task<ActionResult> GetOptions(
        Guid academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await Options.GetOptions(academicTermId, cancellationToken));

    [HttpGet("query")]
    public async Task<ActionResult> Query(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid academicTermId,
        Guid? schedulePlanId,
        CancellationToken cancellationToken)
    {
        var result = await Managed.LoadAuthorizedAsync(
            resourceType,
            resourceId,
            academicTermId,
            schedulePlanId,
            cancellationToken);
        return result.Result is null ? Failure(result.Error) : Ok(result.Result);
    }

    [HttpGet("export.xlsx")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> Export(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid academicTermId,
        Guid? schedulePlanId,
        CancellationToken cancellationToken)
    {
        var result = await Managed.LoadAuthorizedAsync(
            resourceType,
            resourceId,
            academicTermId,
            schedulePlanId,
            cancellationToken);
        if (result.Result is null) return Failure(result.Error);
        var bytes = TimetableExcelExporter.Create(result.Result);
        var fileName = DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.Timetable"), ".xlsx", result.Result.Subject.Name, result.Result.Term.Name);
        return File(bytes, ExcelWorkbookHelper.ContentType, fileName);
    }

    [HttpPost("export/batch.xlsx")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportBatch(
        TimetableBatchExportRequest request,
        CancellationToken cancellationToken)
    {
        var (timetables, error) = await Managed.BatchAsync(request.ResourceType, request.ResourceIds,
            request.AcademicTermId, request.SchedulePlanId, cancellationToken);
        if (timetables is null) return Failure(error);

        var bytes = TimetableExcelExporter.Create(timetables);
        var fileName = DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.TimetableBatch"), ".xlsx", timetables[0].Term.Name);
        return File(bytes, ExcelWorkbookHelper.ContentType, fileName);
    }

    [HttpGet("export.pdf")]
    public async Task<ActionResult> ExportPdf(
        TimetableResourceType resourceType,
        Guid resourceId,
        Guid academicTermId,
        Guid? schedulePlanId,
        CancellationToken cancellationToken)
    {
        var result = await Managed.LoadAuthorizedAsync(
            resourceType,
            resourceId,
            academicTermId,
            schedulePlanId,
            cancellationToken);
        if (result.Result is null) return Failure(result.Error);
        return PdfFile(result.Result);
    }

    [HttpPost("export/batch.pdf")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf")]
    public async Task<ActionResult> ExportBatchPdf(
        TimetableBatchExportRequest request,
        CancellationToken cancellationToken)
    {
        var (timetables, error) = await Managed.BatchAsync(request.ResourceType, request.ResourceIds,
            request.AcademicTermId, request.SchedulePlanId, cancellationToken);
        if (timetables is null) return Failure(error);

        var fileName = DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.TimetableBatch"), ".pdf", timetables[0].Term.Name);
        return File(
            TimetablePdfExporter.Create(timetables, brandingOptions.ShortName, officialDocumentOptions.FontPath),
            "application/pdf",
            fileName);
    }

    [HttpPost("display-links/export.xlsx")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportDisplayLinks(VenueDisplayLinkExportRequest request, CancellationToken cancellationToken)
    {
        var classroomIds = request.ClassroomIds.Distinct().ToArray();
        var buildingIds = request.BuildingIds.Distinct().ToArray();
        if (classroomIds.Length + buildingIds.Length == 0)
            return ValidationProblem(SharedResourceText.Get("TimetableManagement.Messages.RoomOrBuildingRequired"), statusCode: StatusCodes.Status400BadRequest);
        if (classroomIds.Length > 200)
            return ValidationProblem(SharedResourceText.Get("TimetableManagement.Messages.RoomExportLimit"), statusCode: StatusCodes.Status400BadRequest);
        if (buildingIds.Length > 100)
            return ValidationProblem(SharedResourceText.Get("TimetableManagement.Messages.BuildingExportLimit"), statusCode: StatusCodes.Status400BadRequest);
        var rows = await Options.DisplayLinksAsync(classroomIds, buildingIds, cancellationToken);
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.VenueDisplayLinks"), [SharedResourceText.Get("Exports.VenueDisplay.DisplayType"), SharedResourceText.Get("Exports.VenueDisplay.Venue"), SharedResourceText.Get("Exports.VenueDisplay.RelativeLink")], rows);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.VenueDisplayLinks"), ".xlsx"));
    }

    private ActionResult Failure(TimetableFailure? error) => error switch
    {
        TimetableFailure.Missing => NotFound(),
        TimetableFailure.Forbidden => Forbid(),
        TimetableFailure.InvalidType => ValidationProblem(SharedResourceText.Get("TimetableManagement.Messages.InvalidTimetableType")),
        TimetableFailure.InvalidSelection => ValidationProblem(
            SharedResourceText.Get("TimetableManagement.Messages.InvalidExportSelection"), statusCode: StatusCodes.Status400BadRequest),
        _ => throw new InvalidOperationException()
    };

    private ActionResult PdfFile(TimetableData timetable) =>
        File(
            TimetablePdfExporter.Create(timetable, brandingOptions.ShortName, officialDocumentOptions.FontPath),
            "application/pdf",
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.Timetable"), ".pdf", timetable.Subject.Name, timetable.Term.Name));
}
