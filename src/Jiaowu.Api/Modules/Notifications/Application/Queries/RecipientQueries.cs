using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Queries;

internal sealed class RecipientQueries(AppDbContext db, CurrentUserScope current)
{
    private readonly RecipientScope recipients = new(db);

    public async Task<NotificationResult> GetRecipients(
        Guid? collegeId,
        string? role,
        Guid? administrativeClassId,
        Guid? teachingTaskId,
        string? keyword,
        string? cursor = null,
        int pageSize = 30,
        CancellationToken cancellationToken = default)
    {
        var scope = current;
        if (scope.IsInRole(SystemRoles.Teacher) &&
            !RecipientScope.IsSchoolAdministrator(scope) &&
            !scope.IsInRole(SystemRoles.CollegeAdmin) &&
            !scope.IsInRole(SystemRoles.Counselor))
        {
            return new Denied();
        }

        var resolvedCollegeId = RecipientScope.IsSchoolAdministrator(scope)
            ? null
            : await recipients.ResolveSenderCollegeIdAsync(scope, cancellationToken);
        if (!RecipientScope.IsSchoolAdministrator(scope) && !resolvedCollegeId.HasValue)
            return new Blocked(SharedResourceText.Get("Notifications.Messages.RecipientCollegeMissing"));

        var filter = new MessageRecipientFilter(
            collegeId,
            Normalize(role),
            administrativeClassId,
            teachingTaskId,
            Normalize(keyword));
        if (filter.Role is not null && !SystemRoles.All.Contains(filter.Role))
            return new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidIdentityType"));

        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<RecipientCursor>(cursor, out var after))
            return new InvalidCursor(SharedResourceText.Get("Notifications.Messages.InvalidRecipientCursor"));
        var source = recipients.ApplyRecipientFilter(
            recipients.ScopedRecipientQuery(scope, resolvedCollegeId),
            filter);
        var total = await source.CountAsync(cancellationToken);
        if (after is not null)
        {
            source = source.Where(x => x.DisplayName.CompareTo(after.DisplayName) > 0 ||
                x.DisplayName == after.DisplayName && x.Id.CompareTo(after.Id) > 0);
        }
        var users = await source
            .OrderBy(x => x.DisplayName)
            .ThenBy(x => x.Id)
            .Take(pageSize + 1)
            .Select(user => new
            {
                user.Id,
                user.DisplayName,
                user.UserName,
                user.StaffNumber,
                CollegeName = db.Colleges
                    .Where(college => college.Id == user.CollegeId)
                    .Select(college => college.Name)
                    .FirstOrDefault(),
                StudentNumber = db.Students
                    .Where(student => student.UserId == user.Id)
                    .Select(student => student.StudentNumber)
                    .FirstOrDefault(),
                ClassName = db.Students
                    .Where(student => student.UserId == user.Id)
                    .Select(student => student.AdministrativeClass!.Name)
                    .FirstOrDefault(),
                TeacherNumber = db.Teachers
                    .Where(teacher => teacher.UserId == user.Id)
                    .Select(teacher => teacher.TeacherNumber)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        var hasMore = users.Count > pageSize;
        users = users.Take(pageSize).ToList();
        var userIds = users.Select(x => x.Id).ToArray();
        var roleRows = await db.UserRoles.AsNoTracking()
            .Where(x => userIds.Contains(x.UserId))
            .Join(
                db.Roles.AsNoTracking(),
                userRole => userRole.RoleId,
                roleEntity => roleEntity.Id,
                (userRole, roleEntity) => new
                {
                    userRole.UserId,
                    RoleName = roleEntity.Name!
                })
            .ToListAsync(cancellationToken);
        var rolesByUser = roleRows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(x => x.RoleName).Distinct().ToArray());

        var last = users.LastOrDefault();
        return new Data(new
        {
            Items = users.Select(user => new
            {
                user.Id,
                user.DisplayName,
                user.UserName,
                Number = user.StudentNumber ?? user.TeacherNumber ?? user.StaffNumber,
                user.CollegeName,
                user.ClassName,
                Roles = rolesByUser.GetValueOrDefault(user.Id, [])
            }),
            Total = total,
            HasMore = hasMore,
            NextCursor = hasMore && last is not null
                ? CursorToken.Encode(new RecipientCursor(last.DisplayName, last.Id))
                : null,
            PageSize = pageSize
        });
    }

    private sealed record RecipientCursor(string DisplayName, Guid Id);

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
