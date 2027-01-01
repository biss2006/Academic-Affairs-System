using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.StudentDisciplines.Application;
using Jiaowu.Api.Modules.StudentDisciplines.Application.Commands;
using Jiaowu.Api.Modules.StudentDisciplines.Application.Queries;
using Jiaowu.Api.Modules.StudentDisciplines.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.StudentAffairsAdmin + "," + SystemRoles.SuperAdmin)]
[Route("api/student-disciplines")]
public sealed class StudentDisciplinesController(AppDbContext db, ICurrentUserDataScope currentUserDataScope, IConfiguration configuration, IWebHostEnvironment environment, ILogger<StudentDisciplinesController> logger) : ControllerBase
{
    private DisciplineQueries Queries => new(db, currentUserDataScope.Current);
    private DisciplineCommands Commands => new(db, currentUserDataScope.Current);

    private IActionResult Respond(DisciplineResult result) => result.Status switch
    {
        DisciplineStatus.Found => Ok(result.Value),
        DisciplineStatus.Saved => NoContent(),
        DisciplineStatus.Missing => NotFound(),
        DisciplineStatus.Invalid when result.Value is null => BadRequest(),
        DisciplineStatus.Invalid => BadRequest(result.Value),
        DisciplineStatus.Conflict => Conflict(result.Value),
        _ => throw new InvalidOperationException()
    };

    [HttpGet("types")]
    public async Task<IActionResult> Types(CancellationToken token) =>
        Respond(await Queries.Types(token));

    [HttpPut("types")]
    [Authorize(Roles = SystemRoles.StudentAffairsAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<IActionResult> SetTypes([FromBody] string[] names, CancellationToken token) =>
        Respond(await Commands.SetTypes(names, token));

    [HttpGet("students")]
    public async Task<IActionResult> SearchStudents(string? keyword, CancellationToken token) =>
        Respond(await Queries.SearchStudents(keyword, token));

    [HttpGet]
    public async Task<IActionResult> List(string? keyword, StudentDisciplineState? state, string? disciplineType, DateOnly? dateFrom, DateOnly? dateTo, int page = 1, int pageSize = 20, CancellationToken token = default) =>
        Respond(await Queries.List(keyword, state, disciplineType, dateFrom, dateTo, page, pageSize, token));

    private static string[] ExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Class", "DisciplineType", "Status", "DecisionDate", "EffectiveDate", "DecisionNumber",
        "DecisionAuthority");
    [HttpGet("export-columns")]
    public IActionResult ExportColumns() => Ok(ExportHeaders);

    [HttpGet("export")]
    public async Task<IActionResult> Export(string? keyword, StudentDisciplineState? state, string? disciplineType, DateOnly? dateFrom, DateOnly? dateTo, CancellationToken token, string? columns = null, string? format = null)
    {
        var rows = await Queries.ExportRows(keyword, state, disciplineType, dateFrom, dateTo, token);
        if (rows is null) return BadRequest(SharedResourceText.Get("StudentDisciplines.Messages.TooManyResults"));
        if (columns is not null || format is not null) return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.DisciplineRecords"), ExportHeaders, rows, columns, format);
        return File(ExcelWorkbookHelper.Create(SharedResourceText.Get("Exports.Sheets.DisciplineRecords"), ExportHeaders, rows), ExcelWorkbookHelper.ContentType, SharedResourceText.Get("Exports.Sheets.DisciplineRecords") + ".xlsx");
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken token) =>
        Respond(await Queries.Detail(id, token));

    [HttpPost]
    public async Task<IActionResult> Create(DisciplineInput input, CancellationToken token) =>
        Respond(await Commands.Create(input, token));

    [HttpPost("{id:guid}/transition")]
    [ApprovalWindow("StudentDiscipline")]
    public async Task<IActionResult> Transition(Guid id, TransitionInput input, CancellationToken token) =>
        Respond(await Commands.Transition(id, input, token));

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, DisciplineInput input, CancellationToken token) =>
        Respond(await Commands.Update(id, input, token));

    [HttpGet("{id:guid}/attachments")]
    public async Task<IActionResult> Attachments(Guid id, CancellationToken token) =>
        Respond(await Queries.Attachments(id, token));

    [HttpPost("{id:guid}/attachments")]
    [RequestSizeLimit(104857600)]
    public async Task<IActionResult> Upload(Guid id, [FromForm] List<IFormFile> files, CancellationToken token) =>
        Respond(await Commands.Upload(id, files, configuration, environment, logger, token));

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Download(Guid id, Guid attachmentId, CancellationToken token)
    {
        var file = await Queries.Download(id, attachmentId, token);
        if (file is null) return NotFound();
        Response.ContentType = "application/octet-stream";
        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.ContentLength = file.Length;
        await new ApprovalAttachmentStorage(configuration, environment).CopyToAsync(file.StorageProvider, file.StorageKey, Response.Body, token);
        return new EmptyResult();
    }
}
