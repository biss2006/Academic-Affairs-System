using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Modules.Personnel.Application;
using Jiaowu.Api.Modules.Personnel.Application.Queries;
using Jiaowu.Api.Modules.Personnel.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Policy = AppPermissions.UsersManage)]
[Route("api/users")]
public sealed class UsersExcelController(
    AppDbContext db,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private static readonly string[] HeaderKeys =
    [
        "Username", "Name", "InitialPassword", "StaffOrStudentNumber", "CollegeCode", "Role", "Status"
    ];

    [HttpGet("template")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadTemplate()
    {
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("ExcelImport.Templates.AccountSheet"),
            TabularExport.LocalizeHeaders(HeaderKeys),
            [],
            [
                SharedResourceText.Get("ExcelImport.Accounts.Username"),
                SharedResourceText.Get("ExcelImport.Accounts.Roles", string.Join(", ", SystemRoles.All)),
                SharedResourceText.Get("ExcelImport.Accounts.Password"),
                SharedResourceText.Get("ExcelImport.Accounts.Profile"),
                SharedResourceText.Get("ExcelImport.Accounts.Status")
            ], validateTemplate: true);
        return File(bytes, ExcelWorkbookHelper.ContentType, DownloadFileName.Template(SharedResourceText.Get("Exports.FileNames.UsersAndAccess"), ".xlsx"));
    }

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "Username", "Name", "StaffOrStudentNumber", "CollegeCode", "Role", "Status");

    [HttpGet("export-columns")]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<IActionResult> Export(
        string? keyword = null,
        string? roleName = null,
        Guid? collegeId = null,
        bool? isEnabled = null,
        bool? hasLoggedIn = null,
        CancellationToken cancellationToken = default,
        string? columns = null, string? format = null)
    {
        var rows = await new UserExportQueries(db, userManager).ExportAsync(
            keyword, roleName, collegeId, isEnabled, hasLoggedIn, cancellationToken);
        if (columns is not null || format is not null)
        {
            var exportRows = rows.Select(row => (IReadOnlyList<object?>)[row[0], row[1], row[3], row[4], row[5], row[6]]).ToList();
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.UsersAndAccess"), ExportHeaders, exportRows, columns, format);
        }
        var bytes = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.UsersAndAccess"), TabularExport.LocalizeHeaders(HeaderKeys), rows);
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.UsersAndAccess"), ".xlsx"));
    }

    [HttpPost("import")]
    [TrackExcelImport("identity", "users")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ExcelImportResult>> Import(
        IFormFile file,
        CancellationToken cancellationToken,
        bool validateOnly = false)
    {
        IReadOnlyList<ExcelRow> rows;
        try
        {
            rows = await ExcelWorkbookHelper.ReadAsync(file, TabularExport.DefaultHeaders(HeaderKeys),
                cancellationToken, localizedHeaderKeys: HeaderKeys);
        }
        catch (InvalidDataException exception)
        {
            return ValidationProblem(exception.Message);
        }
        if (rows.Count == 0) return ValidationProblem(SharedResourceText.Get("UsersExcel.Messages.NoAccountsToImport"));

        var outcome = await new UserImportCommands(db, userManager).ImportAsync(
            rows, User.FindFirstValue(ClaimTypes.NameIdentifier), validateOnly, cancellationToken);
        if (outcome.Errors is { } errors) return ImportValidationProblem(errors);
        if (outcome.IdentityError is { } error) return IdentityValidationProblem(error, outcome.RowNumber);
        return Ok(outcome.Result);
    }

    [HttpPut("{id:guid}/password")]
    public async Task<IActionResult> ResetPassword(Guid id, ResetUserPasswordRequest request)
    {
        var result = await UserCommands.ResetPassword(userManager, id, request);
        return result.Status switch
        {
            PeopleStatus.Missing => NotFound(),
            PeopleStatus.Saved => NoContent(),
            PeopleStatus.IdentityError when result.Value is IdentityResult error => IdentityValidationProblem(error),
            _ => throw new InvalidOperationException()
        };
    }

    private ActionResult ImportValidationProblem(IReadOnlyList<string> errors)
    {
        foreach (var error in errors.Take(50))
            ModelState.AddModelError("file", error);
        if (errors.Count > 50)
            ModelState.AddModelError("file", SharedResourceText.Get("ExcelImport.MoreErrors", errors.Count - 50));
        return ValidationProblem(ModelState);
    }

    private ActionResult IdentityValidationProblem(
        IdentityResult result,
        int? rowNumber = null)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(
                "identity",
                rowNumber.HasValue
                    ? SharedResourceText.Get("ExcelImport.Row.Detail", rowNumber, error.Description)
                    : error.Description);
        return ValidationProblem(ModelState);
    }
}
