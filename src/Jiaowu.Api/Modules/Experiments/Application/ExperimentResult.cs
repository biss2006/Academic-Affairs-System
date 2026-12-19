using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Experiments.Application;

internal enum ExperimentStatus { Found, Created, Queued, Updated, Missing, Forbidden, Invalid, Conflict }

internal sealed record ExperimentResult(ExperimentStatus Status, object? Value = null, string? Detail = null)
{
    public static ExperimentResult Found(object value) => new(ExperimentStatus.Found, value);
    public static ExperimentResult Created(object value) => new(ExperimentStatus.Created, value);
    public static ExperimentResult Queued(object value) => new(ExperimentStatus.Queued, value);
    public static ExperimentResult Updated() => new(ExperimentStatus.Updated);
    public static ExperimentResult Missing() => new(ExperimentStatus.Missing);
    public static ExperimentResult Forbidden() => new(ExperimentStatus.Forbidden);
    public static ExperimentResult Invalid(string detail) => new(ExperimentStatus.Invalid, Detail: detail);
    public static ExperimentResult Conflict(string detail) => new(ExperimentStatus.Conflict, Detail: detail);
    public static ExperimentResult Archived() => Conflict(SharedResourceText.Get("Experiments.Task.ArchivedReadOnly"));
}
