using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application;

internal sealed record CourseApprovalRoute(string Type, string ReviewerRole);

internal sealed class CourseApprovalRouting(AppDbContext db)
{
    internal const string Exemption = "CourseExemption";
    internal const string Deferred = "DeferredExam";
    internal const string Substitution = "CourseSubstitution";
    private const string AnyManager = "AnyManager";
    private static readonly string[] Types = [Exemption, Deferred, Substitution];

    public async Task<CourseApprovalRoute[]> SettingsAsync(CancellationToken ct)
    {
        var settings = await db.ApprovalRouteSettings.AsNoTracking()
            .ToDictionaryAsync(x => x.Type, x => x.ReviewerRole, ct);
        return Types.Select(type => new CourseApprovalRoute(type, settings.GetValueOrDefault(type, AnyManager))).ToArray();
    }

    public Task<bool> UpdateAsync(string type, string role, CancellationToken ct)
    {
        if (!Types.Contains(type) || role is not (AnyManager or SystemRoles.CollegeAdmin or SystemRoles.AcademicAdmin))
            return Task.FromResult(false);
        var retry = false;
        return db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            if (retry) db.ChangeTracker.Clear();
            retry = true;
            var setting = await db.ApprovalRouteSettings.SingleOrDefaultAsync(x => x.Type == type, ct);
            if (setting is null)
                db.ApprovalRouteSettings.Add(new ApprovalRouteSetting { Type = type, ReviewerRole = role });
            else
                setting.ReviewerRole = role;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }, ct, IsolationLevel.Serializable);
    }

    public async Task<string> SnapshotAsync(string type, CancellationToken ct) =>
        await db.ApprovalRouteSettings.AsNoTracking().Where(x => x.Type == type)
            .Select(x => x.ReviewerRole).FirstOrDefaultAsync(ct) ?? AnyManager;

    public async Task QueueAsync(string type, Guid id, string reviewerRole, Guid collegeId,
        NotificationText title, NotificationText content, CancellationToken ct)
    {
        var college = reviewerRole is AnyManager or SystemRoles.CollegeAdmin;
        var academic = reviewerRole is AnyManager or SystemRoles.AcademicAdmin;
        var memberships = from membership in db.UserRoles
                          join role in db.Roles on membership.RoleId equals role.Id
                          select new { membership.UserId, Role = role.Name! };
        var candidates = memberships.Where(x =>
            (college && x.Role == SystemRoles.CollegeAdmin) ||
            (academic && x.Role == SystemRoles.AcademicAdmin)).Select(x => x.UserId);
        // Resolve all roles of each candidate just as the authenticated request does.
        var rows = await (from user in db.Users
                          join membership in memberships on user.Id equals membership.UserId
                          where user.IsEnabled && candidates.Contains(user.Id)
                          select new { user.Id, user.CollegeId, membership.Role }).ToListAsync(ct);
        var link = $"/approvals?tab=pending&type={type}&id={id}";
        foreach (var recipient in rows.GroupBy(x => new { x.Id, x.CollegeId }))
        {
            var roles = recipient.Select(x => x.Role).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var scope = new CurrentUserScope(recipient.Key.Id, null, recipient.Key.CollegeId,
                EffectiveDataScopeResolver.Resolve(roles), roles);
            if (scope.CanAccessCollege(collegeId))
                db.Notifications.Add(NotificationText.Create(scope.UserId, title, content, link, NotificationCategory.Approval));
        }
    }
}
