namespace Jiaowu.Api.Modules.Grades.Contracts;

public sealed record SaveGradeStatisticsRefreshScheduleRequest(
    bool IsEnabled,
    int IntervalSeconds,
    int BatchSize);

public sealed record CreateGradeAnalyticsCommentRequest(
    string? Content,
    bool IsAnonymous);
