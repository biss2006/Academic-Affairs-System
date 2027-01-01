using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Notifications.Contracts;

public sealed record PortalAnnouncementRequest(
    [param: Required, StringLength(120)] string Title, [param: Required, StringLength(10000)] string Content,
    [param: Required, StringLength(32)] string Category, [param: Required, StringLength(120)] string Publisher,
    bool IsPublished, bool IsPinned, DateTime? StartsAt, DateTime? EndsAt, bool IsRichText = false);
