using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

public sealed partial class ApprovalsController
{
    private ApprovalAuditQueries AuditQueries => new(db, QueryScope);

    // Audit access is independent of the role assigned to the current review stage.
    // Only school-wide or explicitly college-scoped managers may use this endpoint.
    [HttpGet("audit")]
    [Authorize(Roles = Managers + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin)]
    public async Task<ActionResult<ApprovalAuditPage>> Audit(string type, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)page * pageSize > 100000) return BadRequest();
        var queries = AuditQueries;
        if (!queries.CanAuditType(type)) return Forbid();
        var result = await queries.ListAsync(type, page, pageSize, ct);
        return result is null
            ? BadRequest(new { message = SharedResourceText.Get("ApprovalsAudit.Messages.UnsupportedApprovalType") })
            : Ok(result);
    }

    [HttpGet("audit/{type}/{id:guid}")]
    [Authorize(Roles = Managers + "," + SystemRoles.DormitoryAdmin + "," + SystemRoles.StudentAffairsAdmin)]
    public async Task<ActionResult<ApprovalAuditDetail>> AuditDetail(string type, Guid id, Guid? secondaryId, CancellationToken ct)
    {
        var queries = AuditQueries;
        if (!queries.CanAuditType(type)) return Forbid();
        var result = await queries.DetailAsync(type, id, secondaryId, ct);
        return result is null ? NotFound() : Ok(result);
    }
}
