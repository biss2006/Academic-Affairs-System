using Jiaowu.Api.Modules.BaseData.Application.Queries;
using Jiaowu.Api.Modules.BaseData.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/courses")]
public sealed class CoursesExcelController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache) : ControllerBase
{
    private const string WriteRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private static readonly string[] HeaderKeys =
    [
        "CatalogCourseCode", "CourseName", "EnglishTitle", "OfferingCollegeCode", "CourseCategoryCode", "CourseNature",
        "Credits", "TotalHours", "LectureHours", "PracticeHours", "AssessmentMethod", "GradeEvaluationMethod",
        "CourseDescription", "Enabled", "SortOrder"
    ];

    [HttpGet("template")]
    [Authorize(Roles = WriteRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadTemplate()
    {
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("ExcelImport.Templates.CoursesSheet"),
            TabularExport.LocalizeHeaders(HeaderKeys),
            [],
            [
                SharedResourceText.Get("ExcelImport.CourseCatalog.Headers"),
                SharedResourceText.Get("ExcelImport.CourseCatalog.References"),
                SharedResourceText.Get("ExcelImport.CourseCatalog.Nature"),
                SharedResourceText.Get("ExcelImport.CourseCatalog.Assessment"),
                SharedResourceText.Get("ExcelImport.CourseCatalog.Codes"),
                SharedResourceText.Get("ExcelImport.CourseCatalog.Scope"),
                SharedResourceText.Get("ExcelImport.CourseCatalog.Hours")
            ], validateTemplate: true);
        return File(
            bytes,
            ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template(SharedResourceText.Get("Exports.Sheets.CourseCatalog"), ".xlsx"));
    }

    [HttpGet("export-columns")]
    public IActionResult ExportColumns() => Ok(TabularExport.LocalizeHeaders(HeaderKeys));

    [HttpGet("export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(
        string? keyword = null,
        Guid? collegeId = null,
        Guid? categoryId = null,
        CourseNature? nature = null,
        bool? isEnabled = null,
        CancellationToken cancellationToken = default,
        bool? isArchived = null,
        string? columns = null,
        string? format = null)
    {
        var rows = await new CourseQueries(db, currentUserDataScope).ExportRowsAsync(
            keyword, collegeId, categoryId, nature, isEnabled, isArchived, cancellationToken);
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.CourseCatalog"), TabularExport.LocalizeHeaders(HeaderKeys), rows, columns, format);
    }

    [HttpPost("import")]
    [Authorize(Roles = WriteRoles)]
    [TrackExcelImport("courses", "course-catalog")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ExcelImportResult>> Import(
        IFormFile file,
        CancellationToken cancellationToken,
        bool validateOnly = false)
    {
        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(
                file,
                TabularExport.DefaultHeaders(HeaderKeys.Where(key => key != "GradeEvaluationMethod").ToArray()),
                cancellationToken, localizedHeaderKeys: HeaderKeys);
        }
        catch (InvalidDataException exception)
        {
            return ValidationProblem(exception.Message);
        }

        if (rows.Count == 0)
            return ValidationProblem(SharedResourceText.Get("CoursesExcel.Messages.NoCourseData"));

        var outcome = await new CourseImportCommands(db, currentUserDataScope, cache)
            .ImportAsync(rows, validateOnly, cancellationToken);
        if (outcome.Errors is { } errors) return ImportValidationProblem(errors);
        if (outcome.Conflict)
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("CoursesExcel.Messages.ImportFailed"),
                Detail = SharedResourceText.Get("CoursesExcel.Messages.InvalidCourseImport"),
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
}
