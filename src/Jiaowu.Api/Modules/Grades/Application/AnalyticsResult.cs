namespace Jiaowu.Api.Modules.Grades.Application;

internal abstract record AnalyticsResult
{
    internal sealed record Data(object Value) : AnalyticsResult;
    internal sealed record BadInput(string Message) : AnalyticsResult;
    internal sealed record Invalid(string Detail) : AnalyticsResult;
    internal sealed record InvalidSchedule(string Title) : AnalyticsResult;
    internal sealed record CommentCreated(Guid CourseId) : AnalyticsResult;
    internal sealed record Queued(Guid Id) : AnalyticsResult;
    internal sealed record Missing : AnalyticsResult;
    internal sealed record Denied : AnalyticsResult;
    internal sealed record Saved : AnalyticsResult;
}
