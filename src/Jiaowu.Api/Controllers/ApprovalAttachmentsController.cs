using System.Net.Mime;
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
[Route("api/approval-attachments")]
public sealed class ApprovalAttachmentsController(AppDbContext db, ICurrentUserDataScope scope,
    IConfiguration configuration, IWebHostEnvironment environment) : ControllerBase
{
    private static readonly string[] Types = ["CourseExemption", "DeferredExam", "AssessmentDeclaration"];

    [HttpGet("policy/{type}")]
    public async Task<IActionResult> Policy(string type, CancellationToken ct)
    {
        if (!Types.Contains(type, StringComparer.Ordinal)) return NotFound();
        var policy = await db.ApprovalAttachmentPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == type, ct)
            ?? ApprovalAttachmentPoliciesController.Default(type);
        return Ok(new { policy.AllowedExtensions, policy.MaxFileBytes, policy.MaxFileCount });
    }

    [HttpGet("{type}/{id:guid}")]
    public async Task<IActionResult> List(string type, Guid id, CancellationToken ct)
    {
        if (!await CanRead(type, id, ct)) return NotFound();
        return Ok(await db.ApprovalAttachments.AsNoTracking().Where(x => x.ApprovalType == type && x.ApprovalId == id)
            .OrderBy(x => x.CreatedAt).Select(x => new { x.Id, x.FileName, x.Length }).ToListAsync(ct));
    }

    [HttpGet("{type}/{id:guid}/{attachmentId:guid}")]
    public async Task<IActionResult> Download(string type, Guid id, Guid attachmentId, CancellationToken ct)
    {
        if (!await CanRead(type, id, ct)) return NotFound();
        var file = await db.ApprovalAttachments.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == type && x.ApprovalId == id && x.Id == attachmentId, ct);
        if (file is null) return NotFound();
        Response.ContentType = MediaTypeNames.Application.Octet;
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.ContentLength = file.Length;
        await new ApprovalAttachmentStorage(configuration, environment).CopyToAsync(file.StorageProvider, file.StorageKey, Response.Body, ct);
        return new EmptyResult();
    }

    private async Task<bool> CanRead(string type, Guid id, CancellationToken ct)
    {
        if (!Types.Contains(type, StringComparer.Ordinal)) return false;
        // Reuse the approval progress endpoint's business-specific access checks.
        var result = await new ApprovalsController(db, scope).GetProgress(type, id, ct);
        return result.Result is OkObjectResult;
    }
}
