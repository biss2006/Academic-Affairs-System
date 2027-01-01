namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal abstract record AnnouncementChange
{
    internal sealed record Created(Guid Id) : AnnouncementChange;
    internal sealed record Saved : AnnouncementChange;
    internal sealed record Missing : AnnouncementChange;
    internal sealed record Invalid(string Detail) : AnnouncementChange;
}
