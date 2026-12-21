using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal static class ScheduleJobAccess
{
    public static async Task RequireManagerAsync(AppDbContext db, Guid? id, CancellationToken token)
    {
        var user = await db.Users.AsNoTracking().Where(x => x.Id == id && x.IsEnabled)
            .Select(x => new { x.LockoutEnabled, x.LockoutEnd }).SingleOrDefaultAsync(token);
        if (user is null || user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow ||
            !await (from assignment in db.UserRoles
                    join role in db.Roles on assignment.RoleId equals role.Id
                    where assignment.UserId == id &&
                        (role.Name == SystemRoles.SuperAdmin || role.Name == SystemRoles.AcademicAdmin)
                    select assignment.UserId).AnyAsync(token))
            throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.ManagerRequired"));
    }
}
