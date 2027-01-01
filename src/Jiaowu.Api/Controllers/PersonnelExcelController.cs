using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Modules.Personnel.Application;
using Jiaowu.Api.Modules.Personnel.Application.Queries;
using Jiaowu.Api.Modules.Personnel.Application.Commands;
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
[Authorize(Roles = ReadRoles)]
[Route("api/personnel")]
public sealed class PersonnelExcelController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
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

    private const string ExportRoles =
        WriteRoles + "," + SystemRoles.Counselor;

    private static readonly string[] TeacherHeaderKeys =
    [
        "TeacherNumber", "Name", "Gender", "CollegeCode", "ProfessionalTitle", "EmploymentStatus", "HireDate",
        "TeacherType", "Phone", "Email", "Notes"
    ];

    private static readonly string[] StudentHeaderKeys =
    [
        "StudentNumber", "Name", "Gender", "AdministrativeClassCode", "EnrollmentCohort", "EnrollmentDate",
        "StudentStatus", "DateOfBirth", "EnglishName", "IdentityNumber", "Nationality", "Ethnicity", "PoliticalStatus",
        "NativePlace", "RegisteredAddress", "ResidentialAddress", "PostalCode", "Phone", "Email", "Qq", "WeChat",
        "EmergencyContact", "EmergencyRelationship", "EmergencyPhone", "SpecialFlag", "SpecialNotes", "Biography",
        "Notes"
    ];

    private static readonly string[] StudentCurrentCourseHeaderKeys =
    [
        "StudentNumber", "Name", "College", "Major", "AdministrativeClass", "CurrentCourses", "Credits",
        "TotalCredits"
    ];

    [HttpGet("{kind}/template")]
    [Authorize(Roles = WriteRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadTemplate(string kind)
    {
        if (!TryGetHeaders(kind, out var headers)) return NotFound();
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("ExcelImport.Templates.PersonnelSheet"),
            TabularExport.LocalizeHeaders(headers),
            [],
            [
                SharedResourceText.Get("ExcelImport.Personnel.Headers"),
                kind.Equals("teachers", StringComparison.OrdinalIgnoreCase)
                    ? SharedResourceText.Get("ExcelImport.Personnel.Teacher")
                    : SharedResourceText.Get("ExcelImport.Personnel.Student"),
                SharedResourceText.Get("ExcelImport.Personnel.Upsert"),
                SharedResourceText.Get("ExcelImport.Personnel.Dates"),
                SharedResourceText.Get("ExcelImport.BaseData.Atomic")
            ], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Template(RegistryName(kind), ".xlsx"));
    }

    [HttpGet("{kind}/export-columns")]
    [Authorize(Roles = ExportRoles)]
    public IActionResult ExportColumns(string kind) => TryGetHeaders(kind, out var headers) ? Ok(TabularExport.LocalizeHeaders(headers)) : NotFound();

    [HttpGet("{kind}/export")]
    [Authorize(Roles = ExportRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(
        string kind,
        [FromQuery] PersonnelQuery query,
        CancellationToken cancellationToken,
        string? columns = null,
        string? format = null)
    {
        if (!TryGetHeaders(kind, out var headers)) return NotFound();
        var rows = await new PersonnelQueries(db, currentUserDataScope).ExportAsync(kind, query, cancellationToken);
        return TabularExport.Create(this, RegistryName(kind), TabularExport.LocalizeHeaders(headers), rows, columns, format);
    }

    [HttpGet("students/current-courses/export")]
    [Authorize(Roles = ExportRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> ExportStudentCurrentCourses(
        [FromQuery] PersonnelQuery query,
        [FromQuery] Guid[]? studentIds,
        CancellationToken cancellationToken)
    {
        var rows = await new PersonnelQueries(db, currentUserDataScope).CurrentCoursesAsync(query, studentIds, cancellationToken);
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("Exports.Sheets.CurrentCourseEnrollments"),
            TabularExport.LocalizeHeaders(StudentCurrentCourseHeaderKeys),
            rows);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.CurrentCourseEnrollments"), ".xlsx"));
    }

    [HttpPost("{kind}/import")]
    [Authorize(Roles = WriteRoles)]
    [TrackExcelImport("personnel", "registry", "kind")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ExcelImportResult>> Import(
        string kind,
        IFormFile file,
        CancellationToken cancellationToken,
        bool validateOnly = false)
    {
        if (!TryGetHeaders(kind, out var headers)) return NotFound();
        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(file, TabularExport.DefaultHeaders(headers), cancellationToken,
                localizedHeaderKeys: headers);
        }
        catch (InvalidDataException exception)
        {
            return ValidationProblem(exception.Message);
        }
        if (rows.Count == 0) return ValidationProblem(SharedResourceText.Get("DormitoryServices.Import.NoData"));

        var outcome = await new PersonnelImportCommands(db, currentUserDataScope, cache)
            .ImportAsync(kind, rows, validateOnly, cancellationToken);
        if (outcome.Errors is { } errors) return ImportValidationProblem(errors);
        if (outcome.Result is { } result) return Ok(result);
        return Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("PersonnelExcel.Messages.ImportFailed"),
            Detail = SharedResourceText.Get("PersonnelExcel.Messages.DuplicateCodeOrInvalidReference"),
            Status = StatusCodes.Status409Conflict
        });
    }

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50))
            ModelState.AddModelError("file", error);
        if (errors.Count > 50)
            ModelState.AddModelError("file", SharedResourceText.Get("ExcelImport.MoreErrors", errors.Count - 50));
        return ValidationProblem(ModelState);
    }

    private static bool TryGetHeaders(string kind, out string[] headers)
    {
        if (kind.Equals("teachers", StringComparison.OrdinalIgnoreCase))
        {
            headers = TeacherHeaderKeys;
            return true;
        }
        if (kind.Equals("students", StringComparison.OrdinalIgnoreCase))
        {
            headers = StudentHeaderKeys;
            return true;
        }
        headers = [];
        return false;
    }

    private static string RegistryName(string kind) =>
        kind.Equals("teachers", StringComparison.OrdinalIgnoreCase)
            ? SharedResourceText.Get("Exports.Sheets.TeacherRegistry")
            : SharedResourceText.Get("Exports.Sheets.StudentRegistry");
}
