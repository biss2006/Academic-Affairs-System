using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/approval-attachment-policies")]
public sealed class ApprovalAttachmentPoliciesController(AppDbContext db) : ControllerBase
{

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var policies = await db.ApprovalAttachmentPolicies.AsNoTracking().ToListAsync(ct);
        return Ok(AttachmentPolicyCommands.Types.Select(type => policies.FirstOrDefault(p => p.ApprovalType == type) ?? Default(type)));
    }

    [HttpPut("{type}")]
    public async Task<IActionResult> Put(string type, ApprovalAttachmentPolicyRequest request, CancellationToken ct)
    {
        if (!AttachmentPolicyCommands.Types.Contains(type, StringComparer.Ordinal)) return NotFound();
        var message = await new AttachmentPolicyCommands(db).SaveAsync(type, request, ct);
        return message is null ? NoContent() : BadRequest(new { message });
    }

    public static ApprovalAttachmentPolicy Default(string type) => ApprovalAttachmentPolicy.Default(type);
}
