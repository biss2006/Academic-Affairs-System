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
    private const string ApprovalType = "StudentLeave";
    private readonly ApprovalAttachmentStorage storage = new(configuration, environment);

    [HttpGet("policy")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> Policy(CancellationToken ct)
    {
        var policy = await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == ApprovalType, ct)
            ?? ApprovalAttachmentPoliciesController.Default(ApprovalType);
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
        if (!Enum.IsDefined(request.Type) || request.StartAt == default || request.EndAt <= request.StartAt ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            return BadRequest(new { message = SharedResourceText.Get("StudentLeaveAttachments.Messages.InvalidLeaveRequest") });
        var studentId = await db.Students.Where(x => x.UserId == scope.Current.UserId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (studentId is null) return Forbid();
        var policy = await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == ApprovalType, ct)
            ?? ApprovalAttachmentPoliciesController.Default(ApprovalType);
        if (request.Files.Sum(x => x.Length) > 104_857_600)
            return BadRequest(new { message = SharedResourceText.Get("StudentLeaveAttachments.Messages.AttachmentsTotalTooLarge") });
        for (var i = 0; i < request.Files.Count; i++)
        {
            var file = request.Files[i];
            var error = ApprovalAttachmentValidation.Validate(policy, file.FileName, file.Length, i);
            if (error != AttachmentValidationError.None)
                return BadRequest(new { message = SharedResourceText.Get("StudentLeaveAttachments.Messages.AttachmentLimits"), error = error.ToString() });
        }
        var provider = await db.ApprovalAttachmentStorageSettings.AsNoTracking()
            .Where(x => x.Id == ApprovalAttachmentStorageController.SettingId).Select(x => x.Provider).SingleOrDefaultAsync(ct) ?? "Local";
        var leave = new StudentLeave { StudentId = studentId.Value, Type = request.Type, StartAt = request.StartAt.UtcDateTime,
            EndAt = request.EndAt.UtcDateTime, Reason = request.Reason.Trim() };
        var writtenKeys = new List<string>();
        var saving = false;
        try
        {
            foreach (var file in request.Files)
            {
                var key = Guid.NewGuid().ToString("N");
                await using var source = file.OpenReadStream();
                try { await storage.PutAsync(provider, key, source, ct); }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Attachment write did not complete for storage key {StorageKey}; check for an orphaned remote object.", key);
                    throw;
                }
                writtenKeys.Add(key);
                db.ApprovalAttachments.Add(new ApprovalAttachment { ApprovalType = ApprovalType, ApprovalId = leave.Id,
                    UploadedByUserId = scope.Current.UserId, FileName = file.FileName, Length = file.Length,
                    StorageProvider = provider, StorageKey = key });
            }
            db.StudentLeaves.Add(leave);
            saving = true;
            await db.SaveChangesAsync(ct);
            return Ok(new { leave.Id });
        }
        catch
        {
            if (saving)
                logger.LogError("Attachment database save failed or its outcome is unknown for application {LeaveId}; retained storage keys {StorageKeys} for reconciliation.", leave.Id, string.Join(',', writtenKeys));
            else foreach (var key in writtenKeys)
                    try { await storage.DeleteAsync(provider, key, CancellationToken.None); }
                    catch (Exception ex) { logger.LogError(ex, "Failed to remove orphaned attachment {StorageKey}.", key); }
            throw;
        }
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
