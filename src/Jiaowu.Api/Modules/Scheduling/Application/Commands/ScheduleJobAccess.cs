using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal static class ScheduleJobAccess
{
    public static async Task RequireManagerAsync(AppDbContext db, Guid? id, CancellationToken token)
    {
        if (!await AcademicManagerAccess.IsActiveAsync(db, id, token))
            throw new ScheduleJobException(NotificationText.Resource("Schedules.Job.ManagerRequired"));
    }
}
