using static Jiaowu.Api.Modules.CampusServices.Application.FeeAmounts;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Jiaowu.Api.Modules.CampusServices.Application.Queries;

internal sealed class FeeCatalogQueries(AppDbContext db, ClaimsPrincipal user)
{
    public async Task<CampusResult> List(CancellationToken ct)
    {
        var query = db.FeeCatalogItems.AsNoTracking();
        if (!user.IsInRole(SystemRoles.SuperAdmin) && !user.IsInRole(SystemRoles.AcademicAdmin)) query = query.Where(x => x.IsEnabled);
        var rows = await query.OrderBy(x => x.Name).ToListAsync(ct);
        return CampusResult.Found(rows.Select(x => new { x.Id, x.Name, x.Description, PresetAmounts = Amounts(x.PresetAmountsJson), x.AllowCustomAmount, x.IsEnabled }));
    }

    public async Task<CampusResult> Payments(CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return CampusResult.Forbidden();
        var query = db.FeeCatalogPayments.AsNoTracking();
        if (!user.IsInRole(SystemRoles.SuperAdmin) && !user.IsInRole(SystemRoles.AcademicAdmin)) query = query.Where(x => x.Student!.UserId == userId);
        return CampusResult.Found(await query.OrderByDescending(x => x.CreatedAt).Take(500).Select(x => new { x.Id, x.ItemName, x.Amount, x.CreatedAt, x.Student!.StudentNumber, StudentName = x.Student.Name }).ToListAsync(ct));
    }
}
