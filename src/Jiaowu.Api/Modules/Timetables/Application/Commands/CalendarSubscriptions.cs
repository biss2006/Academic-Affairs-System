using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;

namespace Jiaowu.Api.Modules.Timetables.Application.Commands;

internal sealed class CalendarSubscriptions(AppDbContext db)
{
    public async Task EnableAsync(ApplicationUser user, bool rotate, CancellationToken cancellationToken)
    {
        if (!rotate && !string.IsNullOrWhiteSpace(user.CalendarSubscriptionStamp)) return;
        user.CalendarSubscriptionStamp = PersonalCalendarService.CreateStamp();
        user.CalendarSubscriptionCreatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DisableAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        user.CalendarSubscriptionStamp = null;
        user.CalendarSubscriptionCreatedAt = null;
        await db.SaveChangesAsync(cancellationToken);
    }
}
