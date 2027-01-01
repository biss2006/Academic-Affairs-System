using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.CampusServices.Application.Commands;
using Jiaowu.Api.Modules.CampusServices.Application.Queries;
using Jiaowu.Api.Modules.CampusServices.Contracts;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/campus-registrations")]
public sealed class CampusRegistrationsController(AppDbContext db, ICurrentUserDataScope scope) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;
    private CampusRegistrationCommand Commands => new(db, scope.Current);

    [HttpGet("projects")]
    public async Task<ActionResult> GetProjects([FromQuery] string? keyword, CancellationToken ct) =>
        this.Respond(await new CampusRegistrationQueries(db, scope.Current).GetProjects(keyword, ct));

    [HttpPost("projects")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> CreateProject(ProjectRequest request, CancellationToken ct)
    {
        var result = await new CampusProjectCommands(db, scope.Current).CreateProject(request, ct);
        if (result.Value is Guid id) return Created($"api/campus-registrations/projects/{id}", new { Id = id });
        return this.Respond(result);
    }

    [HttpPut("projects/{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> UpdateProject(Guid id, ProjectRequest request, CancellationToken ct) =>
        this.Respond(await new CampusProjectCommands(db, scope.Current).UpdateProject(id, request, ct));

    [HttpPost("projects/{id:guid}/apply")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("CampusRegistration")]
    public async Task<ActionResult> Apply(Guid id, ApplyRequest request, CancellationToken ct) =>
        this.CampusResponse(await Commands.ApplyAsync(id, request.Note, ct));

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Mine(CancellationToken ct) =>
        this.Respond(await new CampusRegistrationQueries(db, scope.Current).Mine(ct));

    [HttpGet("wallet/mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyWallet(CancellationToken ct) =>
        this.Respond(await new CampusWalletQueries(db, scope.Current).GetMyWallet(ct));

    [HttpPost("wallets/students/{studentId:guid}/adjust")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> AdjustWallet(Guid studentId, WalletAdjustmentRequest request, CancellationToken ct) =>
        this.Respond(await new CampusWalletCommands(db, scope.Current).AdjustWallet(studentId, request, ct));

    [HttpGet("wallets/students")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetStudentWallets(
        [FromQuery] string? keyword,
        [FromQuery] int? grade,
        [FromQuery] Guid? collegeId,
        [FromQuery] Guid? majorId,
        [FromQuery] Guid? administrativeClassId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        this.Respond(await new CampusWalletQueries(db, scope.Current).GetStudentWallets(
            keyword, grade, collegeId, majorId, administrativeClassId, page, pageSize, ct));

    [HttpGet("wallets/filter-options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetWalletFilterOptions(CancellationToken ct) =>
        this.Respond(await new CampusWalletQueries(db, scope.Current).GetWalletFilterOptions(ct));

    [HttpGet("wallets/adjustment-template.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public IActionResult DownloadWalletAdjustmentTemplate() => File(
        ExcelWorkbookHelper.Create(SharedResourceText.Get("ExcelImport.Wallet.Sheet"),
            CampusWalletCommands.Columns.Select(key => SharedResourceText.Get("Exports.Columns." + key)).ToArray(), [],
            [SharedResourceText.Get("ExcelImport.Wallet.Amount"), SharedResourceText.Get("ExcelImport.Wallet.Reason")],
            validateTemplate: true),
        ExcelWorkbookHelper.ContentType, DownloadFileName.Document(SharedResourceText.Get("ExcelImport.Wallet.File"), ".xlsx"));

    private static string[] WalletExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "College", "Major", "AdministrativeClass", "Balance");
    [HttpGet("wallets/export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult WalletExportHeadersColumns() => Ok(WalletExportHeaders);

    [HttpGet("wallets/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportWallets(
        [FromQuery] string? keyword,
        [FromQuery] int? grade,
        [FromQuery] Guid? collegeId,
        [FromQuery] Guid? majorId,
        [FromQuery] Guid? administrativeClassId,
        CancellationToken ct, string? columns = null, string? format = null)
    {
        var exportRows = await new CampusWalletQueries(db, scope.Current).ExportAsync(
            keyword, grade, collegeId, majorId, administrativeClassId, ct);
        if (exportRows is null) return Forbid();
        if (columns is not null || format is not null) return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.StudentBalances"), WalletExportHeaders, exportRows, columns, format);
        return File(ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.StudentBalances"), WalletExportHeaders, exportRows), ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.StudentBalances"), ".xlsx"));
    }

    [HttpPost("wallets/import-adjustments")]
    [Authorize(Roles = Managers)]
    [TrackExcelImport("campus-wallet", "adjustments")]
    public async Task<ActionResult> ImportWalletAdjustments(IFormFile file, CancellationToken ct)
    {
        IReadOnlyList<ExcelRow> rows;
        try { rows = await ExcelWorkbookHelper.ReadAsync(file, CampusWalletCommands.Headers, ct, localizedHeaderKeys: CampusWalletCommands.Columns); }
        catch (InvalidDataException ex) { return BadRequest(new { message = ex.Message }); }
        return this.Respond(await new CampusWalletCommands(db, scope.Current).ImportAsync(rows, ct));
    }

    [HttpPost("applications/{id:guid}/cancel")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Cancel(Guid id, CancellationToken ct) =>
        this.Respond(await new CampusOrderCommands(db, scope.Current).Cancel(id, ct));

    [HttpGet("applications")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetApplications(
        [FromQuery] Guid? projectId,
        [FromQuery] CampusRegistrationApplicationStatus? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct = default) =>
        this.Respond(await new CampusRegistrationQueries(db, scope.Current).GetApplications(projectId, status, page, pageSize, ct));

    private static string[] ApplicationExportHeaders => TabularExport.LocalizeHeaders(
        "ProjectCode", "ProjectName", "StudentNumber", "Name", "ApplicationStatus", "SubmittedAt", "AmountDue",
        "PaymentStatus", "ReviewComment");
    [HttpGet("applications/export-columns")]
    [Authorize(Roles = Managers)]
    public IActionResult ApplicationExportHeadersColumns() => Ok(ApplicationExportHeaders);

    [HttpGet("applications/export.xlsx")]
    [Authorize(Roles = Managers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportApplications(
        [FromQuery] Guid? projectId,
        [FromQuery] CampusRegistrationApplicationStatus? status,
        CancellationToken ct, string? columns = null, string? format = null)
    {
        var exportRows = await new CampusRegistrationQueries(db, scope.Current).ExportAsync(projectId, status, ct);
        if (columns is not null || format is not null) return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.CampusRegistrationAndPayment"), ApplicationExportHeaders, exportRows, columns, format);
        var content = ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.FileNames.CampusRegistrationAndPayment"), ApplicationExportHeaders, exportRows);
        return File(content, ExcelWorkbookHelper.ContentType, DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.CampusRegistrationAndPayment"), ".xlsx"));
    }

    [HttpPost("applications/{id:guid}/review")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Review(Guid id, ReviewRequest request, CancellationToken ct) =>
        this.CampusResponse(await Commands.ReviewAsync(id, request.Approved, request.Comment, ct));

    [HttpPost("orders/{id:guid}/confirm-offline")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> ConfirmOffline(Guid id, OfflinePaymentRequest request, CancellationToken ct) =>
        this.Respond(await new CampusOrderCommands(db, scope.Current).ConfirmOffline(id, request, ct));

    [HttpPost("orders/{id:guid}/pay-balance")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> PayByBalance(Guid id, CancellationToken ct) =>
        this.Respond(await new CampusOrderCommands(db, scope.Current).PayByBalance(id, ct));
}
