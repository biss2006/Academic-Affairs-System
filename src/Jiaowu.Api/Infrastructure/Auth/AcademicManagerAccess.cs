using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Auth;

internal static class AcademicManagerAccess
{
    public static async Task<bool> IsActiveAsync(AppDbContext db, Guid? id, CancellationToken token)
    {
        if (id is null || id == Guid.Empty) return false;
        var user = await db.Users.AsNoTracking().Where(x => x.Id == id && x.IsEnabled)
            .Select(x => new { x.LockoutEnabled, x.LockoutEnd }).SingleOrDefaultAsync(token);
        return user is not null && !(user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow) &&
            await (from assignment in db.UserRoles
                    join role in db.Roles on assignment.RoleId equals role.Id
                    where assignment.UserId == id &&
                        (role.Name == SystemRoles.SuperAdmin || role.Name == SystemRoles.AcademicAdmin)
                    select assignment.UserId).AnyAsync(token);
    }
}
