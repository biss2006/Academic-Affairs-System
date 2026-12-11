using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    private async Task NotifyThesisParticipant(Guid? recipient, string key, string title, string link, CancellationToken ct)
    {
        if (recipient is not { } userId || userId == UserScope.UserId || !await db.Users.AnyAsync(x => x.Id == userId && x.IsEnabled, ct)) return;
        db.Notifications.Add(NotificationText.Create(userId, NotificationText.Resource(key),
            NotificationText.Resource("Notifications.Templates.GraduationTheses.ThesisName", title), link, NotificationCategory.Approval));
    }

    private async Task NotifyThesisManagers(Guid collegeId, string key, string title, string link, CancellationToken ct)
    {
        var managerRoles = Managers.Split(',');
        var candidates = await db.Users.AsNoTracking().Where(u => u.IsEnabled && db.UserRoles.Any(ur => ur.UserId == u.Id &&
            db.Roles.Any(r => r.Id == ur.RoleId && managerRoles.Contains(r.Name!))))
            .Select(u => new { u.Id, u.CollegeId }).ToListAsync(ct);
        var ids = candidates.Select(x => x.Id).ToArray();
        var roles = await (from ur in db.UserRoles join role in db.Roles on ur.RoleId equals role.Id
            where ids.Contains(ur.UserId) select new { ur.UserId, role.Name }).ToListAsync(ct);
        var byUser = roles.ToLookup(x => x.UserId);
        foreach (var candidate in candidates)
        {
            var names = byUser[candidate.Id].Where(x => x.Name is not null).Select(x => x.Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var recipientScope = new CurrentUserScope(candidate.Id, null, candidate.CollegeId, EffectiveDataScopeResolver.Resolve(names), names);
            if (candidate.Id != UserScope.UserId && recipientScope.CanAccessCollege(collegeId))
                db.Notifications.Add(NotificationText.Create(candidate.Id, NotificationText.Resource(key),
                    NotificationText.Resource("Notifications.Templates.GraduationTheses.ThesisName", title), link, NotificationCategory.Approval));
        }
    }

    private static string SelectionLink(Guid batchId, string tab) => $"/graduation-theses?tab={tab}&selection={batchId}";
    private static string ProcessLink(Guid projectId, string tab) => $"/graduation-theses?tab={tab}&process={projectId}";

    private async Task NotifySelectionParticipants(ThesisSelectionApplication application, string key, bool notifyManagers, CancellationToken ct)
    {
        var project = application.Project!;
        var studentUser = await db.Students.Where(x => x.Id == project.StudentId).Select(x => x.UserId).SingleAsync(ct);
        var advisorUser = await db.Teachers.Where(x => x.Id == application.AdvisorId).Select(x => x.UserId).SingleAsync(ct);
        await NotifyThesisParticipant(studentUser, key, application.Title, SelectionLink(project.BatchId, "student"), ct);
        await NotifyThesisParticipant(advisorUser, key, application.Title, SelectionLink(project.BatchId, "advisor"), ct);
        if (notifyManagers)
            await NotifyThesisManagers(project.Batch!.CollegeId, "Notifications.Templates.GraduationTheses.SelectionCollegePending", application.Title, SelectionLink(project.BatchId, "manage"), ct);
    }
}
