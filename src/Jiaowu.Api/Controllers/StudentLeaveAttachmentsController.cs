using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Net.Mime;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/student-leave-attachments")]
public sealed class StudentLeaveAttachmentsController(
    AppDbContext db, ICurrentUserDataScope scope, IConfiguration configuration, IWebHostEnvironment environment,
    ILogger<StudentLeaveAttachmentsController> logger) : ControllerBase
{
    private const string ApprovalType = LeaveAttachmentCommand.ApprovalType;
    private readonly ApprovalAttachmentStorage storage = new(configuration, environment);

    [HttpGet("policy")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> Policy(CancellationToken ct)
    {
        var policy = await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == ApprovalType, ct)
            ?? ApprovalAttachmentPolicy.Default(ApprovalType);
        return Ok(new { policy.AllowedExtensions, policy.MaxFileBytes, policy.MaxFileCount });
    }

    // Persist the application and all attachment metadata together so reviewers cannot
    // see a submitted application while its files are still being uploaded.
    [HttpPost]
    [Authorize(Roles = SystemRoles.Student)]
    [RequestSizeLimit(105_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 105_000_000)]
    [ApprovalWindow("StudentLeave")]
    public async Task<IActionResult> Create([FromForm] CreateLeaveWithAttachments request, CancellationToken ct)
    {
        var command = new LeaveAttachmentCommand(db, scope, storage, logger);
        var result = await command.CreateAsync(request.Type, request.StartAt, request.EndAt, request.Reason, request.Files, ct);
        return result is LeaveAttachmentError error
            ? BadRequest(new { message = error.Message, error = error.Error })
            : this.ApprovalMessageResponse(result);
    }

    [HttpGet("{leaveId:guid}")]
    public async Task<IActionResult> List(Guid leaveId, CancellationToken ct)
    {
        if (!await CanRead(leaveId, ct)) return NotFound();
        return Ok(await db.ApprovalAttachments.AsNoTracking().Where(x => x.ApprovalType == ApprovalType && x.ApprovalId == leaveId)
            .OrderBy(x => x.CreatedAt).Select(x => new { x.Id, x.FileName, x.Length }).ToListAsync(ct));
    }

    [HttpGet("{leaveId:guid}/{attachmentId:guid}")]
    public async Task<IActionResult> Download(Guid leaveId, Guid attachmentId, CancellationToken ct)
    {
        if (!await CanRead(leaveId, ct)) return NotFound();
        var file = await db.ApprovalAttachments.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == attachmentId && x.ApprovalType == ApprovalType && x.ApprovalId == leaveId, ct);
        if (file is null) return NotFound();
        Response.ContentType = MediaTypeNames.Application.Octet;
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.ContentLength = file.Length;
        await storage.CopyToAsync(file.StorageProvider, file.StorageKey, Response.Body, ct);
        return new EmptyResult();
    }

    private Task<bool> CanRead(Guid leaveId, CancellationToken ct)
    {
        var current = scope.Current;
        var manager = current.IsInRole(SystemRoles.SuperAdmin) || current.IsInRole(SystemRoles.AcademicAdmin) || current.IsInRole(SystemRoles.CollegeAdmin);
        var all = manager && current.Scope == DataScope.All;
        var collegeId = manager ? current.RestrictedCollegeId : Guid.Empty;
        return db.StudentLeaves.AsNoTracking().AnyAsync(x => x.Id == leaveId &&
            (x.Student!.UserId == current.UserId || all || manager && x.Student.AdministrativeClass!.Major!.CollegeId == collegeId), ct);
    }
}

public sealed class CreateLeaveWithAttachments
{
    public StudentLeaveType Type { get; init; }
    public DateTimeOffset StartAt { get; init; }
    public DateTimeOffset EndAt { get; init; }
    [MaxLength(500)] public string Reason { get; init; } = "";
    public List<IFormFile> Files { get; init; } = [];
}
