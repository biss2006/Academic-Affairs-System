using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Experiments.Domain;

internal static class ExperimentRules
{
    public static bool IsTaskOperable(TeachingTask task) =>
        task.Status == TeachingTaskStatus.Published;

    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static DateTime? NormalizeSelectionTime(DateTime? value)
    {
        if (!value.HasValue) return null;
        if (value.Value.Kind == DateTimeKind.Utc) return value.Value;
        var china = TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");
        return TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(value.Value, DateTimeKind.Unspecified), china);
    }

    public static List<string>? NormalizeBatchProjectNames(IReadOnlyList<string>? names)
    {
        if (names is null || names.Count == 0) return null;
        return names.Select(name => name.Trim()).ToList();
    }

    public static string ProjectCode(string prefix, int index, int count) =>
        count == 1
            ? prefix
            : $"{prefix}-{index.ToString($"D{Math.Max(2, count.ToString().Length)}")}";

    public static string? PublicationError(ExperimentProject project)
    {
        if (!IsTaskOperable(project.TeachingTask!))
            return "Experiments.Task.ArchivedReadOnly";
        if (project.Status != ExperimentProjectStatus.Draft)
            return "Experiments.Project.DraftOnlyForPublish";
        var hasSchedule = project.ArrangementMode == ExperimentArrangementMode.Centralized
            ? project.ScheduleEntryId.HasValue || project.Sessions.Any(x =>
                x.Status == ExperimentSessionStatus.Scheduled)
            : project.Sessions.Any(x => x.Status == ExperimentSessionStatus.Scheduled);
        if (!hasSchedule)
            return project.ArrangementMode == ExperimentArrangementMode.Centralized
                ? "Experiments.Project.BindBeforePublish"
                : "Experiments.Project.SessionBeforePublish";
        if (project.Sessions.Any(x =>
                x.Status == ExperimentSessionStatus.Scheduled &&
                (x.SessionDate < project.StartDate ||
                 x.SessionDate > project.EndDate)))
            return "Experiments.Project.SessionOutsideOpenWindow";
        if (project.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
            (project.SelectionStartsAt is null || project.SelectionEndsAt is null ||
             project.SelectionStartsAt >= project.SelectionEndsAt))
            return "Experiments.Project.EnrollmentWindowRequired";
        if (project.ArrangementMode == ExperimentArrangementMode.SelfScheduled &&
            project.Sessions.Any(x => x.Status == ExperimentSessionStatus.Scheduled &&
                                      x.Instructors.Count == 0))
            return "Experiments.Session.InstructorRequired";

        return null;
    }
}
