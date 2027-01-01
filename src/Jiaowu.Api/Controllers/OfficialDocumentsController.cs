using Jiaowu.Api.Modules.OfficialDocuments.Application;
using Jiaowu.Api.Modules.OfficialDocuments.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/official-documents")]
public sealed class OfficialDocumentsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    OfficialDocumentService service,
    IOptions<OfficialDocumentOptions> options) : ControllerBase
{
    private DocumentAccess Access => new(db, currentUserDataScope);
    private DocumentCommands Commands => new(db, currentUserDataScope, service, options);

    private const string Managers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;
    private const string Readers = Managers + "," + SystemRoles.Student;

    [HttpGet]
    [Authorize(Roles = Readers)]
    public async Task<ActionResult> List(
        OfficialDocumentType? type,
        OfficialDocumentStatus? status,
        Guid? studentId,
        int? grade,
        Guid? collegeId,
        Guid? majorId,
        Guid? administrativeClassId,
        CancellationToken cancellationToken,
        string? cursor = null,
        int pageSize = 20)
    {
        if (pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("OfficialDocuments.Messages.InvalidBatchSize"));
        if (!CursorToken.TryDecode<OfficialDocumentCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("OfficialDocuments.Messages.InvalidCursor"));

        var source = Access.AccessibleDocuments().AsNoTracking();
        if (type.HasValue) source = source.Where(x => x.Type == type);
        if (status.HasValue) source = source.Where(x => x.Status == status);
        if (studentId.HasValue) source = source.Where(x => x.StudentId == studentId);
        if (grade.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Grade == grade);
        if (collegeId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId);
        if (majorId.HasValue) source = source.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId);
        if (administrativeClassId.HasValue) source = source.Where(x => x.Student!.AdministrativeClassId == administrativeClassId);
        if (after is not null)
            source = source.Where(x => x.IssuedAt < after.IssuedAt ||
                (x.IssuedAt == after.IssuedAt && x.Id.CompareTo(after.Id) < 0));

        var selfService = SharedResourceText.Get("OfficialDocuments.Issuer.Student");
        var rows = await source
            .OrderByDescending(x => x.IssuedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new
            {
                x.Id,
                x.DocumentNumber,
                x.Type,
                x.Status,
                x.StudentId,
                x.Student!.StudentNumber,
                StudentName = x.Student.Name,
                CollegeName = x.Student.AdministrativeClass!.Major!.College!.Name,
                x.Purpose,
                x.IssuedAt,
                IssuedByName = x.Student.UserId == x.IssuedByUserId
                    ? selfService
                    : x.IssuedByUser!.DisplayName,
                x.InvalidatedAt,
                x.InvalidationReason,
                x.ReissuedFromDocumentId,
                DownloadCount = x.Downloads.Count,
                LastDownloadedAt = x.Downloads.Max(download => (DateTime?)download.CreatedAt)
            })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        var total = cursor is null ? await Access.AccessibleDocuments().CountAsync(x =>
            (!type.HasValue || x.Type == type) && (!status.HasValue || x.Status == status) &&
            (!studentId.HasValue || x.StudentId == studentId) &&
            (!grade.HasValue || x.Student!.AdministrativeClass!.Grade == grade) &&
            (!collegeId.HasValue || x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId) &&
            (!majorId.HasValue || x.Student!.AdministrativeClass!.MajorId == majorId) &&
            (!administrativeClassId.HasValue || x.Student!.AdministrativeClassId == administrativeClassId), cancellationToken) : (int?)null;
        return Ok(new CursorPagedResult<object>(items,
            hasMore && last is not null ? CursorToken.Encode(new OfficialDocumentCursor(last.IssuedAt, last.Id)) : null,
            hasMore, pageSize, total));
    }

    [HttpGet("filters")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> FilterOptions(CancellationToken cancellationToken)
    {
        var students = Access.AccessibleStudents().AsNoTracking();
        var classes = await students.Select(x => new
        {
            x.AdministrativeClassId,
            ClassName = x.AdministrativeClass!.Name,
            x.AdministrativeClass.Grade,
            MajorId = x.AdministrativeClass.MajorId,
            MajorName = x.AdministrativeClass.Major!.Name,
            CollegeId = x.AdministrativeClass.Major.CollegeId,
            CollegeName = x.AdministrativeClass.Major.College!.Name
        }).Distinct().ToListAsync(cancellationToken);
        return Ok(new
        {
            Grades = classes.Select(x => x.Grade).Distinct().OrderByDescending(x => x),
            Colleges = classes.Select(x => new { x.CollegeId, x.CollegeName }).Distinct().OrderBy(x => x.CollegeName),
            Majors = classes.Select(x => new { x.MajorId, x.MajorName, x.CollegeId }).Distinct().OrderBy(x => x.MajorName),
            Classes = classes.Select(x => new { x.AdministrativeClassId, x.ClassName, x.Grade, x.MajorId, x.CollegeId }).Distinct().OrderBy(x => x.ClassName)
        });
    }

    [HttpGet("students/options")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> StudentOptions(
        string? keyword,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 30)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        var source = Access.AccessibleStudents().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var value = keyword.Trim();
            source = source.Where(x =>
                x.StudentNumber.Contains(value) || x.Name.Contains(value));
        }

        var total = await source.CountAsync(cancellationToken);
        var items = await source.OrderBy(x => x.StudentNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                x.Status,
                ClassName = x.AdministrativeClass!.Name,
                MajorName = x.AdministrativeClass.Major!.Name,
                CollegeName = x.AdministrativeClass.Major.College!.Name
            })
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(items, total, page, pageSize));
    }

    [HttpPost]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Issue(
        IssueOfficialDocumentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var document = await Commands.IssueAsync(request.StudentId, request.Type, request.Purpose,
                VerificationBaseUrl(), cancellationToken);
            if (document is null) return NotFound();
            return CreatedAtAction(nameof(Download), new { id = document.Id },
                new { document.Id, document.DocumentNumber });
        }
        catch (OfficialDocumentValidationException exception)
        {
            return ConflictProblem(exception.Message);
        }
    }

    [HttpPost("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> IssueMine(
        SelfIssueOfficialDocumentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var document = await Commands.IssueMineAsync(request.Type, request.Purpose,
                VerificationBaseUrl(), cancellationToken);
            if (document.Reused) return Ok(new { document.Id, document.DocumentNumber, document.Reused });
            return CreatedAtAction(nameof(Download), new { id = document.Id },
                new { document.Id, document.DocumentNumber, Reused = false });
        }
        catch (OfficialDocumentValidationException exception)
        {
            return ConflictProblem(exception.Message);
        }
    }

    [HttpGet("{id:guid}/download")]
    [Authorize(Roles = Readers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Download(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var document = await Commands.DownloadAsync(id, HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(), cancellationToken);
            if (document is null) return NotFound();
            return File(document.PdfContent, "application/pdf",
                DownloadFileName.Document(SharedResourceText.Get("OfficialDocuments.File.Name"), ".pdf", document.DocumentNumber));
        }
        catch (OfficialDocumentValidationException exception)
        {
            return ConflictProblem(exception.Message);
        }
    }

    [HttpGet("{id:guid}/downloads")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> DownloadHistory(
        Guid id,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 20)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        if (!await Access.AccessibleDocuments().AnyAsync(x => x.Id == id, cancellationToken))
            return NotFound();

        var source = db.OfficialDocumentDownloads.AsNoTracking()
            .Where(x => x.OfficialDocumentId == id)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id);
        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.CreatedAt,
                x.DownloadedByUserId,
                DownloadedByName = x.DownloadedByUser!.DisplayName,
                x.IpAddress,
                x.UserAgent
            })
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(items, total, page, pageSize));
    }

    [HttpPost("{id:guid}/invalidate")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Invalidate(
        Guid id,
        InvalidateOfficialDocumentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var document = await Commands.InvalidateAsync(id, request.Reason, cancellationToken);
            if (document is null) return NotFound();
            return Ok(new { document.Id, document.Status, document.InvalidatedAt });
        }
        catch (OfficialDocumentValidationException exception)
        {
            return ConflictProblem(exception.Message);
        }
    }

    [HttpPost("{id:guid}/reissue")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Reissue(
        Guid id,
        ReissueOfficialDocumentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var newDocument = await Commands.ReissueAsync(id, request.Reason, request.Purpose,
                VerificationBaseUrl(), cancellationToken);
            return Ok(new { newDocument.Id, newDocument.DocumentNumber });
        }
        catch (OfficialDocumentNotFoundException)
        {
            return NotFound();
        }
        catch (OfficialDocumentValidationException exception)
        {
            return ConflictProblem(exception.Message);
        }
    }

    [HttpGet("verify/{verificationCode}")]
    [AllowAnonymous]
    [EnableRateLimiting("official-verification")]
    public async Task<ActionResult> Verify(
        string verificationCode,
        CancellationToken cancellationToken)
    {
        var normalized = verificationCode.Trim();
        if (normalized.Length is < 12 or > 128)
            return Ok(new { Found = false, Valid = false });

        var hash = OfficialDocumentService.HashVerificationCode(normalized);
        var documentNumber = normalized.ToUpperInvariant();
        var document = await db.OfficialDocuments.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.VerificationCodeHash == hash ||
                x.DocumentNumber == documentNumber,
                cancellationToken);
        if (document is null) return Ok(new { Found = false, Valid = false });

        var snapshot = OfficialDocumentService.DeserializeSnapshot(document.SnapshotJson);
        var replacementNumber = await db.OfficialDocuments.AsNoTracking()
            .Where(x => x.ReissuedFromDocumentId == document.Id)
            .Select(x => x.DocumentNumber)
            .FirstOrDefaultAsync(cancellationToken);
        return Ok(new
        {
            Found = true,
            Valid = document.Status == OfficialDocumentStatus.Valid,
            document.Status,
            document.DocumentNumber,
            document.Type,
            snapshot.InstitutionName,
            StudentName = MaskName(snapshot.Student.Name),
            StudentNumber = MaskStudentNumber(snapshot.Student.StudentNumber),
            snapshot.Student.CollegeName,
            snapshot.Student.MajorName,
            document.IssuedAt,
            document.InvalidatedAt,
            ReplacementDocumentNumber = replacementNumber,
            PdfSha256 = document.PdfSha256
        });
    }

    private string VerificationBaseUrl()
    {
        var configured = options.Value.PublicBaseUrl;
        if (!string.IsNullOrWhiteSpace(configured)) return configured.TrimEnd('/');
        return $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
    }

    private static string MaskName(string name) => name.Length switch
    {
        0 => "*",
        1 => name,
        2 => name[0] + "*",
        _ => name[0] + new string('*', name.Length - 2) + name[^1]
    };

    private static string MaskStudentNumber(string number) => number.Length <= 4
        ? new string('*', number.Length)
        : number[..2] + new string('*', number.Length - 4) + number[^2..];

    private ConflictObjectResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get("OfficialDocuments.Messages.StateBlocksOperation"),
        Detail = detail,
        Status = StatusCodes.Status409Conflict
    });
}

public sealed record OfficialDocumentCursor(DateTime IssuedAt, Guid Id);

public sealed record IssueOfficialDocumentRequest(
    Guid StudentId,
    OfficialDocumentType Type,
    [param: StringLength(200)] string? Purpose);

public sealed record SelfIssueOfficialDocumentRequest(
    OfficialDocumentType Type,
    [param: StringLength(200)] string? Purpose);

public sealed record InvalidateOfficialDocumentRequest(
    [param: Required, StringLength(500, MinimumLength = 2)] string Reason);

public sealed record ReissueOfficialDocumentRequest(
    [param: Required, StringLength(500, MinimumLength = 2)] string Reason,
    [param: StringLength(200)] string? Purpose);
