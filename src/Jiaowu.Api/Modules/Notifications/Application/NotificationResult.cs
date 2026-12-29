namespace Jiaowu.Api.Modules.Notifications.Application;

internal abstract record NotificationResult
{
    internal sealed record Data(object Value) : NotificationResult;
    internal sealed record Invalid(string Detail) : NotificationResult;
    internal sealed record Blocked(string Detail) : NotificationResult;
    internal sealed record InvalidCursor(string Detail) : NotificationResult;
    internal sealed record Missing : NotificationResult;
    internal sealed record Denied : NotificationResult;
    internal sealed record Saved : NotificationResult;
    internal sealed record SendFailed : NotificationResult;
}
