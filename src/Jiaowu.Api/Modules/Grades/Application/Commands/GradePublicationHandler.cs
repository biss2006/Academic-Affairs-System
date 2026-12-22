using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed record GradesPublished(string CourseName, IReadOnlyCollection<Guid> RecipientIds,
    IReadOnlyCollection<Guid> PartialBatchStudentIds);

internal sealed class GradePublicationHandler(AppDbContext db, StudentAcademicStatisticsService? statistics)
{
    public async Task HandleAsync(GradesPublished published, CancellationToken token)
    {
        // The course statistics worker only scans fully published sheets.
        if (statistics is not null && published.PartialBatchStudentIds.Count > 0)
        {
            await db.SaveChangesAsync(token);
            await statistics.RebuildAsync(published.PartialBatchStudentIds, token);
        }

        NotificationService.StageToUserIds(db, published.RecipientIds,
            NotificationText.Resource("Notifications.Templates.Grades.Published"),
            NotificationText.Resource("Notifications.Templates.Grades.PublishedDetail", published.CourseName),
            "/grades", NotificationCategory.Grade);
    }
}
