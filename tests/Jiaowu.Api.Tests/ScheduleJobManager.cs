using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace Jiaowu.Api.Tests;

internal static class ScheduleJobManager
{
    public static Guid Add(AppDbContext db)
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), DisplayName = "Scheduler" };
        var role = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.AcademicAdmin };
        db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        return user.Id;
    }
}
