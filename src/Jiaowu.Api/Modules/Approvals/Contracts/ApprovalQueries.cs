namespace Jiaowu.Api.Modules.Approvals.Contracts;

public sealed record ApprovalItem(Guid Id, string Type, string Label, string Title, string Desc, DateTime Time, string College, string? Stage = null, Guid? SecondaryId = null, DateTime? DeadlineUtc = null, int[]? MissingHolidayYears = null);
public sealed class ApprovalReviewedItem
{
    // Multiple review events can share an approval ID and timestamp. Keep the tie-breaker off the wire.
    internal Guid SourceId { get; init; }
    public Guid Id { get; init; }
    public string Type { get; init; } = "";
    public string Title { get; init; } = "";
    public DateTime Time { get; init; }
    public string? Comment { get; init; }
    public bool? Approved { get; init; }
}
public sealed record CourseReviewEfficiency(int Count, int OnTime, double AverageHours);
public sealed record ApprovalReviewedResult(IReadOnlyList<ApprovalReviewedItem> Items, int Total);
public sealed record ApprovalPendingResult(IReadOnlyCollection<ApprovalItem> Items, int Total, int Page, int PageSize, IReadOnlyDictionary<string, int> Counts, bool TimelinessEnabled = false);
public sealed record ApprovalProgressStep(string Kind, DateTime Time, string? Comment);
public sealed record ApprovalProgressResponse(string Type, Guid Id, IReadOnlyList<ApprovalProgressStep> Steps, bool HistoryIncomplete = false)
{
    public CourseReminderInfo? Reminder { get; init; }
}

public sealed record CourseReminderInfo(DateTime DeadlineUtc, DateTime? LastSentUtc, DateTime NextAllowedUtc,
    bool CanSend, int[] MissingHolidayYears);

public sealed class ApprovalAuditItem
{
    public Guid Id { get; init; }
    public Guid? SecondaryId { get; init; }
    public string Type { get; init; } = "";
    public string Title { get; init; } = "";
    public string Status { get; init; } = "";
    public DateTime Time { get; init; }
}
public sealed record ApprovalAuditPage(IReadOnlyList<ApprovalAuditItem> Items, int Total);
public sealed record ApprovalAuditEvent(DateTime Time, Guid ActorId, string? ActorName, string Action, string? Comment, string? Stage = null);
public sealed record ApprovalAuditDetail(IReadOnlyList<ApprovalAuditEvent> Events, ApprovalProgressResponse? Progress, string? Description);
