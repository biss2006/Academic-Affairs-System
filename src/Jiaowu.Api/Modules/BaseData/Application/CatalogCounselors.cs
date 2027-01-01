using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application;

internal static class CatalogCounselors
{
    internal static IQueryable<ApplicationUser> EnabledCounselors(this AppDbContext db) =>
        db.Users.AsNoTracking()
            .Where(user =>
                user.IsEnabled &&
                db.UserRoles.Any(userRole =>
                    userRole.UserId == user.Id &&
                    db.Roles.Any(role =>
                        role.Id == userRole.RoleId &&
                        role.Name == SystemRoles.Counselor)));
}
