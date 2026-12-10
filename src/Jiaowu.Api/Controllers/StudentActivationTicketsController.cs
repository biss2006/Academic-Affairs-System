using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/student-activation-tickets")]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin)]
public sealed class StudentActivationTicketsController(
    AppDbContext db, ICurrentUserDataScope scope, StudentActivationTicketService tickets) : ControllerBase
{
    [HttpPost("{studentId:guid}")]
    public async Task<IActionResult> Create(Guid studentId, CancellationToken cancellationToken)
    {
        var current = scope.Current;
        var student = await db.Students.AsNoTracking()
            .Where(x => x.Id == studentId && !x.IsArchived && x.Status == StudentStatus.Active)
            .Where(x => current.Scope == DataScope.All ||
                (current.Scope == DataScope.College && x.AdministrativeClass!.Major!.CollegeId == current.RestrictedCollegeId))
            .Select(x => new { x.Id, x.UserId, x.UpdatedAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (student is null) return NotFound();
        if (student.UserId.HasValue) return Conflict(new { message = SharedResourceText.Get("StudentActivationTickets.Messages.AccountAlreadyActive") });
        Response.Headers.CacheControl = "no-store";
        return Ok(new { Ticket = tickets.Create(student.Id, student.UpdatedAt.Ticks), ValidHours = 24 });
    }
}
