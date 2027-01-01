using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.BaseData.Application.Queries;
using Jiaowu.Api.Modules.BaseData.Application.Commands;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = Administrators)]
[Route("api/base-data")]
public sealed class BaseDataExcelController(AppDbContext db, IAppCache cache) : ControllerBase
{
    private const string Administrators =
        $"{SystemRoles.SuperAdmin},{SystemRoles.AcademicAdmin}";

    private static readonly IReadOnlyDictionary<string, string[]> HeaderKeys =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["campuses"] = ["Code", "DisplayName", "Address", "SortOrder", "Status"],
            ["colleges"] = ["Code", "DisplayName", "ShortName", "ParentCampusCode", "SortOrder", "Status"],
            ["majors"] = ["Code", "DisplayName", "ParentCollegeCode", "DegreeType", "ProgramLength", "SortOrder", "Status"],
            ["classes"] = ["Code", "DisplayName", "ParentMajorCode", "Cohort", "CounselorNumber", "SortOrder", "Status"],
            ["terms"] = ["Code", "DisplayName", "AcademicYear", "TermSeason", "StartDate", "EndDate", "CurrentTerm", "Status"],
            ["buildings"] = ["Code", "DisplayName", "ParentCampusCode", "SortOrder", "Status"],
            ["classrooms"] = ["Code", "DisplayName", "ParentBuildingCode", "Capacity", "ClassroomType", "VenueNature", "Equipment", "SortOrder", "Status"],
            ["course-categories"] = ["Code", "DisplayName", "SortOrder", "Status"]
        };

    [HttpGet("{kind}/template")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadTemplate(string kind)
    {
        if (!TryGetHeaderKeys(kind, out var headers)) return NotFound();
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("ExcelImport.Templates.BaseDataSheet"),
            TabularExport.LocalizeHeaders(headers),
            [],
            [
                SharedResourceText.Get("ExcelImport.BaseData.Headers"),
                SharedResourceText.Get("ExcelImport.BaseData.Codes"),
                SharedResourceText.Get("ExcelImport.BaseData.References"),
                SharedResourceText.Get("ExcelImport.BaseData.Values"),
                SharedResourceText.Get("ExcelImport.BaseData.Atomic")
            ], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Template(KindName(kind), ".xlsx"));
    }

    [HttpGet("{kind}/export-columns")]
    public IActionResult ExportColumns(string kind) =>
        TryGetHeaderKeys(kind, out var headers) ? Ok(TabularExport.LocalizeHeaders(headers)) : NotFound();

    [HttpGet("{kind}/export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(
        string kind,
        CancellationToken cancellationToken,
        bool? isArchived = null,
        string? keyword = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        int? grade = null,
        Guid? campusId = null,
        Guid? buildingId = null,
        int? minimumCapacity = null,
        TeachingVenueNature? teachingVenueNature = null,
        bool? isEnabled = null,
        string? columns = null,
        string? format = null)
    {
        if (!TryGetHeaderKeys(kind, out var headers)) return NotFound();
        var rows = await new CatalogExportQueries(db).GetExportRowsAsync(kind, cancellationToken, isArchived, keyword?.Trim(),
            collegeId, majorId, grade, campusId, buildingId, minimumCapacity,
            teachingVenueNature, isEnabled);
        return TabularExport.Create(this, KindName(kind), TabularExport.LocalizeHeaders(headers), rows, columns, format);
    }

    [HttpPost("{kind}/import")]
    [TrackExcelImport("base-data", "catalog", "kind")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ExcelImportResult>> Import(
        string kind,
        IFormFile file,
        CancellationToken cancellationToken,
        bool validateOnly = false)
    {
        if (!TryGetHeaderKeys(kind, out var headers)) return NotFound();
        IReadOnlyList<ExcelRow> rows;
        try
        {
            var requiredHeaders = kind.Equals("classrooms", StringComparison.OrdinalIgnoreCase)
                ? headers.Where(x => x != "VenueNature").ToArray()
                : headers;
            rows = await ExcelWorkbookHelper.ReadAsync(file, TabularExport.DefaultHeaders(requiredHeaders), cancellationToken,
                localizedHeaderKeys: headers);
        }
        catch (InvalidDataException exception)
        {
            return ValidationProblem(exception.Message);
        }

        if (rows.Count == 0) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Import.NoData"));
        var outcome = await new CatalogImportCommands(db, cache)
            .ImportAsync(kind, rows, validateOnly, cancellationToken);
        if (outcome.Errors is { } errors) return ImportValidationProblem(errors);
        if (outcome.Conflict)
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("BaseDataExcel.Messages.ImportFailed"),
                Detail = SharedResourceText.Get("BaseDataExcel.Messages.InvalidImportReferences"),
                Status = StatusCodes.Status409Conflict
            });
        return Ok(outcome.Result);
    }

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50))
            ModelState.AddModelError("file", error);
        if (errors.Count > 50)
            ModelState.AddModelError("file", SharedResourceText.Get("ExcelImport.MoreErrors", errors.Count - 50));
        return ValidationProblem(ModelState);
    }

    private static bool TryGetHeaderKeys(string kind, out string[] headers) =>
        HeaderKeys.TryGetValue(kind, out headers!);

    private static string KindName(string kind) => kind.ToLowerInvariant() switch
    {
        "campuses" => SharedResourceText.Get("Exports.Sheets.Campus"),
        "colleges" => SharedResourceText.Get("Exports.Sheets.College"),
        "majors" => SharedResourceText.Get("Exports.Sheets.Major"),
        "classes" => SharedResourceText.Get("Exports.Sheets.Class"),
        "terms" => SharedResourceText.Get("Exports.Sheets.Term"),
        "buildings" => SharedResourceText.Get("Exports.Sheets.Building"),
        "classrooms" => SharedResourceText.Get("Exports.Sheets.Classroom"),
        "course-categories" => SharedResourceText.Get("Exports.Sheets.CourseCategory"),
        _ => SharedResourceText.Get("Exports.Sheets.BaseData")
    };
}
