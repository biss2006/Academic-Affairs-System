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

namespace Jiaowu.Api.Modules.Notifications.Application.Queries;

internal sealed class ComposerQueries(AppDbContext db, CurrentUserScope current)
{
    private readonly RecipientScope recipients = new(db);

    public async Task<NotificationResult> GetComposer(CancellationToken cancellationToken)
    {
        var scope = current;
        if (RecipientScope.IsSchoolAdministrator(scope))
        {
            return new Data(await BuildAdministratorComposerAsync(
                scope,
                null,
                MessageAudienceType.School,
                "全校已启用账号",
                cancellationToken));
        }

        if (scope.IsInRole(SystemRoles.CollegeAdmin) ||
            scope.IsInRole(SystemRoles.Counselor))
        {
            var collegeId = await recipients.ResolveSenderCollegeIdAsync(
                scope,
                cancellationToken);
            if (!collegeId.HasValue)
            {
                return new Blocked(
                    SharedResourceText.Get("Notifications.Messages.SendingCollegeMissing"));
            }

            var college = await db.Colleges.AsNoTracking()
                .Where(x => x.Id == collegeId.Value)
                .Select(x => x.Name)
                .FirstOrDefaultAsync(cancellationToken);
            if (college is null)
                return new Blocked(SharedResourceText.Get("Notifications.Messages.CollegeNotFound"));

            return new Data(await BuildAdministratorComposerAsync(
                scope,
                collegeId.Value,
                scope.Scope == DataScope.Class
                    ? MessageAudienceType.Custom
                    : MessageAudienceType.College,
                scope.Scope == DataScope.Class
                    ? "所带行政班成员"
                    : $"{college}全院成员",
                cancellationToken));
        }

        if (scope.IsInRole(SystemRoles.Teacher))
        {
            var tasks = await db.TeachingTasks.AsNoTracking()
                .Where(task =>
                    task.Status != TeachingTaskStatus.Draft &&
                    task.Teachers.Any(item =>
                        item.Teacher!.UserId == scope.UserId))
                .OrderByDescending(task => task.AcademicTerm!.IsCurrent)
                .ThenByDescending(task => task.AcademicTerm!.StartDate)
                .ThenBy(task => task.TaskNumber)
                .Select(task => new
                {
                    task.Id,
                    task.TaskNumber,
                    CourseName = task.Course!.Name,
                    TermName = task.AcademicTerm!.Name,
                    RecipientCount = db.Students.Count(student =>
                        student.Status == StudentStatus.Active &&
                        student.UserId != null &&
                        (task.Classes.Any(item =>
                             item.AdministrativeClassId ==
                             student.AdministrativeClassId) ||
                         db.CourseEnrollments.Any(enrollment =>
                             enrollment.StudentId == student.Id &&
                             enrollment.Status ==
                             CourseEnrollmentStatus.Enrolled &&
                             enrollment.CourseSelectionOffering!
                                 .TeachingTaskId == task.Id)))
                })
                .ToListAsync(cancellationToken);
            return new Data(new
            {
                AudienceType = MessageAudienceType.TeachingTask,
                AudienceName = "所带教学班",
                RecipientCount = 0,
                TeachingTasks = tasks
            });
        }

        return new Denied();
    }

    private async Task<object> BuildAdministratorComposerAsync(
        CurrentUserScope scope,
        Guid? fixedCollegeId,
        MessageAudienceType audienceType,
        string audienceName,
        CancellationToken cancellationToken)
    {
        var counselorOnly = scope.Scope == DataScope.Class &&
                            scope.IsInRole(SystemRoles.Counselor);
        var colleges = await db.Colleges.AsNoTracking()
            .Where(x => !fixedCollegeId.HasValue || x.Id == fixedCollegeId.Value)
            .OrderBy(x => x.Code)
            .Select(x => new { x.Id, x.Code, x.Name })
            .ToListAsync(cancellationToken);
        var administrativeClasses = await db.AdministrativeClasses.AsNoTracking()
            .Where(x =>
                x.IsEnabled &&
                (!counselorOnly || x.CounselorUserId == scope.UserId) &&
                (!fixedCollegeId.HasValue ||
                 x.Major!.CollegeId == fixedCollegeId.Value))
            .OrderByDescending(x => x.Grade)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.Grade,
                CollegeId = x.Major!.CollegeId
            })
            .ToListAsync(cancellationToken);
        var teachingTasks = await db.TeachingTasks.AsNoTracking()
            .Where(x =>
                x.Status != TeachingTaskStatus.Draft &&
                (!counselorOnly ||
                 x.Classes.Any(item =>
                     item.AdministrativeClass!.CounselorUserId == scope.UserId) ||
                 db.CourseEnrollments.Any(enrollment =>
                     enrollment.CourseSelectionOffering!.TeachingTaskId == x.Id &&
                     enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                     enrollment.Student!.AdministrativeClass!.CounselorUserId == scope.UserId)) &&
                (!fixedCollegeId.HasValue ||
                 x.Course!.CollegeId == fixedCollegeId.Value))
            .OrderByDescending(x => x.AcademicTerm!.IsCurrent)
            .ThenByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.TaskNumber)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                CourseName = x.Course!.Name,
                TermName = x.AcademicTerm!.Name,
                CollegeId = x.Course.CollegeId
            })
            .ToListAsync(cancellationToken);
        var recipientCount = await recipients.ScopedRecipientQuery(scope, fixedCollegeId)
            .CountAsync(cancellationToken);

        return new
        {
            AudienceType = audienceType,
            AudienceName = audienceName,
            RecipientCount = recipientCount,
            CanFilterRecipients = true,
            MaximumSelectedRecipients,
            Colleges = colleges,
            Roles = RecipientScope.RoleOptions,
            AdministrativeClasses = administrativeClasses,
            TeachingTasks = teachingTasks
        };
    }
}
