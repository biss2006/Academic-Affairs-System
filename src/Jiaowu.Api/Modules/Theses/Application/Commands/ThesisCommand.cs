using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;

namespace Jiaowu.Api.Modules.Theses.Application.Commands;

internal abstract class ThesisCommand(AppDbContext context, ICurrentUserDataScope current) : ThesisAccess(context, current)
{
    public static async Task<ThesisResult> ExecuteAsync(AppDbContext db, Task<ThesisResult> operation)
    {
        // Failed commands may have staged revisions or notifications before a conflict.
        var saved = false;
        try
        {
            var result = await operation;
            saved = result is ThesisResult.Saved or ThesisResult.Data;
            return result;
        }
        finally
        {
            if (!saved) db.ChangeTracker.Clear();
        }
    }

    protected async Task<ThesisResult> Save(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return new Saved();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        catch (DbUpdateException ex) when (IsForeignKeyViolation(ex))
        {
            return Stale();
        }
    }

    protected static bool IsDuplicateKey(DbUpdateException ex) =>
        ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 } or
            Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 2067 };

    protected static bool IsForeignKeyViolation(DbUpdateException ex) =>
        ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1451 or 1452 } or
            Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 787 or 1811 };

    protected async Task SupersedeProcessRecords(Guid id, CancellationToken ct)
    {
        foreach (var record in await db.ThesisProcessRecords.Where(x => x.ProjectId == id && !x.IsSuperseded).ToListAsync(ct))
        { record.IsSuperseded = true; record.Revision = Guid.NewGuid(); }
    }

    protected static async Task<bool> HasPdfHeader(IFormFile file, CancellationToken ct)
    {
        await using var source = file.OpenReadStream();
        var header = new byte[5];
        return await source.ReadAtLeastAsync(header, header.Length, false, ct) == header.Length &&
            header.AsSpan().SequenceEqual("%PDF-"u8);
    }

    protected void Notify(Guid recipient, NotificationText title, string thesisTitle, Guid projectId, string tab) =>
        db.Notifications.Add(NotificationText.Create(recipient, title,
            NotificationText.Resource("Notifications.Templates.GraduationTheses.ThesisName", thesisTitle),
            $"/graduation-theses?tab={tab}&workflow={projectId}", NotificationCategory.Approval));

    protected async Task NotifyThesisParticipant(Guid? recipient, string key, string title, string link, CancellationToken ct)
    {
        if (recipient is not { } userId || userId == UserScope.UserId || !await db.Users.AnyAsync(x => x.Id == userId && x.IsEnabled, ct)) return;
        db.Notifications.Add(NotificationText.Create(userId, NotificationText.Resource(key),
            NotificationText.Resource("Notifications.Templates.GraduationTheses.ThesisName", title), link, NotificationCategory.Approval));
    }

    protected async Task NotifyThesisManagers(Guid collegeId, string key, string title, string link, CancellationToken ct)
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

    protected static string SelectionLink(Guid batchId, string tab) => $"/graduation-theses?tab={tab}&selection={batchId}";

    protected static string ProcessLink(Guid projectId, string tab) => $"/graduation-theses?tab={tab}&process={projectId}";

    protected async Task NotifySelectionParticipants(ThesisSelectionApplication application, string key, bool notifyManagers, CancellationToken ct)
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
