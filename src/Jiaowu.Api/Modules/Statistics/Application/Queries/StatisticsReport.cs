namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed record StatisticsReport(
    object Data,
    Func<Dictionary<string, IEnumerable<object?[]>>> BuildSheets);
