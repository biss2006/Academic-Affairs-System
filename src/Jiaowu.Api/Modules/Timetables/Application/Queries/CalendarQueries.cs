using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Timetables.Application.Queries;

internal sealed class CalendarQueries(AppDbContext db, PersonalCalendarService personalCalendarService)
{
    public Task<ApplicationUser?> EnabledUserAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(x => x.Id == userId && x.IsEnabled, cancellationToken);

    public async Task<PersonalCalendarResult?> FeedAsync(Guid userId, string accessToken, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null ||
            !personalCalendarService.IsAccessTokenValid(user, accessToken))
            return null;
        return await personalCalendarService.BuildAsync(user, cancellationToken);
    }
}
