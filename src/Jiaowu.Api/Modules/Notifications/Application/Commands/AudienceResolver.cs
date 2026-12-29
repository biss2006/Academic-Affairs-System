using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;
using static Jiaowu.Api.Modules.Notifications.Domain.NotificationRules;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal abstract record Audience
{
    internal sealed record Resolved(MessageAudienceType Type, Guid? Id, string Name, List<Guid> RecipientIds) : Audience;
    internal sealed record Rejected(NotificationResult Error) : Audience;
}

internal sealed class AudienceResolver(AppDbContext db, CurrentUserScope current)
{
    private readonly RecipientScope recipients = new(db);

    internal async Task<Audience> ResolveAsync(SendMessageRequest request, CancellationToken cancellationToken)
    {
        var scope = current;
        if (RecipientScope.IsSchoolAdministrator(scope))
        {
            return await ResolveAdministratorRecipientsAsync(
                scope,
                null,
                request,
                "全校已启用账号",
                cancellationToken);
        }
        else if (scope.IsInRole(SystemRoles.CollegeAdmin) ||
                 scope.IsInRole(SystemRoles.Counselor))
        {
            var collegeId = await recipients.ResolveSenderCollegeIdAsync(
                scope,
                cancellationToken);
            if (!collegeId.HasValue)
            {
                return new Audience.Rejected(new Blocked(
                    SharedResourceText.Get("Notifications.Messages.SendingCollegeMissing")));
            }

            var collegeName = await db.Colleges.AsNoTracking()
                .Where(x => x.Id == collegeId.Value)
                .Select(x => x.Name)
                .FirstOrDefaultAsync(cancellationToken);
            if (collegeName is null)
                return new Audience.Rejected(new Blocked(SharedResourceText.Get("Notifications.Messages.CollegeNotFound")));

            return await ResolveAdministratorRecipientsAsync(
                scope,
                collegeId.Value,
                request,
                scope.Scope == DataScope.Class
                    ? "所带行政班成员"
                    : $"{collegeName}全院成员",
                cancellationToken);
        }
        else if (scope.IsInRole(SystemRoles.Teacher))
        {
            if (!request.TeachingTaskId.HasValue)
                return new Audience.Rejected(new Invalid(SharedResourceText.Get("Notifications.Messages.TeachingClassesRequired")));

            var task = await db.TeachingTasks.AsNoTracking()
                .Where(x =>
                    x.Id == request.TeachingTaskId.Value &&
                    x.Status != TeachingTaskStatus.Draft &&
                    x.Teachers.Any(item =>
                        item.Teacher!.UserId == scope.UserId))
                .Select(x => new
                {
                    x.Id,
                    x.TaskNumber,
                    CourseName = x.Course!.Name
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (task is null)
            {
                return new Audience.Rejected(new Blocked(
                    SharedResourceText.Get("Notifications.Messages.OnlyOwnPublishedClasses")));
            }

            var ids = await GetTeachingTaskRecipientIdsAsync(task.Id, cancellationToken);
            return Resolve(MessageAudienceType.TeachingTask, task.Id, $"{task.TaskNumber} · {task.CourseName}", ids);
        }
        return new Audience.Rejected(new Denied());
    }

    private static Audience Resolve(MessageAudienceType type, Guid? id, string name, List<Guid> ids)
    {
        if (ids.Count == 0)
            return new Audience.Rejected(new Blocked(SharedResourceText.Get("Notifications.Messages.NoActiveRecipientsInScope")));
        return new Audience.Resolved(type, id, name, ids.Distinct().ToList());
    }

    private async Task<List<Guid>> GetTeachingTaskRecipientIdsAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        return await db.Students.AsNoTracking()
            .Where(student =>
                student.Status == StudentStatus.Active &&
                student.UserId != null &&
                db.Users.Any(user =>
                    user.Id == student.UserId &&
                    user.IsEnabled) &&
                (db.TeachingTaskClasses.Any(item =>
                     item.TeachingTaskId == teachingTaskId &&
                     item.AdministrativeClassId ==
                     student.AdministrativeClassId) ||
                 db.CourseEnrollments.Any(enrollment =>
                     enrollment.StudentId == student.Id &&
                     enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                     enrollment.CourseSelectionOffering!.TeachingTaskId ==
                     teachingTaskId)))
            .Select(x => x.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    private async Task<Audience> ResolveAdministratorRecipientsAsync(
        CurrentUserScope scope,
        Guid? fixedCollegeId,
        SendMessageRequest request,
        string defaultAudienceName,
        CancellationToken cancellationToken)
    {
        var source = recipients.ScopedRecipientQuery(scope, fixedCollegeId);
        if (request.RecipientMode == MessageRecipientMode.Scope)
        {
            var type = scope.Scope == DataScope.Class && scope.IsInRole(SystemRoles.Counselor)
                ? MessageAudienceType.Custom
                : fixedCollegeId.HasValue ? MessageAudienceType.College : MessageAudienceType.School;
            return Resolve(type, type == MessageAudienceType.College ? fixedCollegeId : null,
                defaultAudienceName, await source.Select(x => x.Id).ToListAsync(cancellationToken));
        }

        if (request.RecipientMode == MessageRecipientMode.Filtered)
        {
            if (request.RecipientFilter?.Role is not null &&
                !SystemRoles.All.Contains(request.RecipientFilter.Role))
            {
                return new Audience.Rejected(new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidIdentityType")));
            }
            var recipientIds = await recipients.ApplyRecipientFilter(
                    source,
                    request.RecipientFilter)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            return Resolve(MessageAudienceType.Custom, null,
                BuildFilteredAudienceName(request.RecipientFilter),
                recipientIds);
        }

        if (request.RecipientMode == MessageRecipientMode.Selected)
        {
            var requestedIds = request.RecipientUserIds?
                .Distinct()
                .ToArray() ?? [];
            if (requestedIds.Length == 0)
            {
                return new Audience.Rejected(new Invalid(SharedResourceText.Get("Notifications.Messages.RecipientRequired")));
            }
            if (requestedIds.Length > MaximumSelectedRecipients)
            {
                return new Audience.Rejected(new Invalid(
                        SharedResourceText.Get("Notifications.Recipients.SelectionLimit", MaximumSelectedRecipients)));
            }

            var authorizedIds = await source
                .Where(x => requestedIds.Contains(x.Id))
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            if (authorizedIds.Count != requestedIds.Length)
            {
                return new Audience.Rejected(new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidRecipients")));
            }

            return Resolve(MessageAudienceType.Custom, null,
                SharedResourceText.GetDefault("Notifications.Audience.SelectedRecipientCount", authorizedIds.Count),
                authorizedIds);
        }

        return new Audience.Rejected(new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidDeliveryMethod")));
    }

    private static string BuildFilteredAudienceName(MessageRecipientFilter? filter)
    {
        if (filter is null) return SharedResourceText.GetDefault("Notifications.Audience.AllWithinScope");
        var parts = new List<string>();
        if (filter.CollegeId.HasValue) parts.Add(SharedResourceText.GetDefault("Notifications.Audience.SelectedCollege"));
        if (filter.Role is not null)
            parts.Add(RecipientScope.RoleOptions.FirstOrDefault(x => x.Value == filter.Role)?.Label ??
                      filter.Role);
        if (filter.AdministrativeClassId.HasValue) parts.Add(SharedResourceText.GetDefault("Notifications.Audience.SelectedClass"));
        if (filter.TeachingTaskId.HasValue) parts.Add(SharedResourceText.GetDefault("Notifications.Audience.SelectedTeachingClass"));
        if (filter.Keyword is not null) parts.Add(SharedResourceText.GetDefault("Notifications.Audience.SearchKeyword", filter.Keyword));
        return parts.Count == 0
            ? SharedResourceText.GetDefault("Notifications.Audience.AllWithinScope")
            : string.Join(" · ", parts);
    }
}
