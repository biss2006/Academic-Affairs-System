using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Experiments.Application;

internal static class ExperimentPublication
{
    // Old jobs may contain raw exception text. Only render known publication errors.
    public static string ErrorMessage(string? key) => SharedResourceText.Get(key switch
    {
        "Experiments.Job.Invalid" or "Experiments.Messages.ProjectsOutsideScope" or
        "Experiments.Task.ArchivedReadOnly" or "Experiments.Project.DraftOnlyForPublish" or
        "Experiments.Project.BindBeforePublish" or "Experiments.Project.SessionBeforePublish" or
        "Experiments.Project.SessionOutsideOpenWindow" or "Experiments.Project.EnrollmentWindowRequired" or
        "Experiments.Session.InstructorRequired" or "Experiments.Errors.RecordChanged" => key,
        _ => "Experiments.Job.Error"
    });

    public static async Task StageAsync(
        AppDbContext db, ExperimentAccess access,
        ExperimentProject project,
        CancellationToken cancellationToken)
    {
        project.Status = ExperimentProjectStatus.Published;
        project.PublishedAt = DateTime.UtcNow;
        var userIds = await access.RosterUserIdsAsync(project.TeachingTaskId, cancellationToken);
        if (userIds.Count == 0) return;
        var mode = project.ArrangementMode == ExperimentArrangementMode.Centralized
            ? NotificationText.Resource("Notifications.Templates.Experiments.Mode.Centralized")
            : NotificationText.Resource("Notifications.Templates.Experiments.Mode.SelfBooked");
        NotificationService.StageToUserIds(
            db,
            userIds,
            NotificationText.Resource("Notifications.Templates.Experiments.ProjectPublished"),
            NotificationText.Resource("Notifications.Templates.Experiments.ProjectPublishedDetail", project.TeachingTask!.Course!.Name, project.Name, mode),
            "/experiments",
            NotificationCategory.Schedule);
    }
}
