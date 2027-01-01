using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Notifications.Contracts;

public sealed record UpsertVenueDisplayAnnouncementRequest(
    [param: Required, StringLength(120)] string Title,
    [param: Required, StringLength(1000)] string Content,
    VenueDisplayAnnouncementScope Scope,
    Guid? TargetId,
    bool IsPublished,
    bool IsPinned,
    bool IsUrgent,
    [param: Range(0, 100)] int Priority,
    DateTime? StartsAt,
    DateTime? EndsAt);
