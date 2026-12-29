using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Notifications.Contracts;

public sealed record SendMessageRequest(
    [Required, StringLength(200)] string Title,
    [Required, StringLength(20000)] string Content,
    Guid? TeachingTaskId = null,
    MessageRecipientMode RecipientMode = MessageRecipientMode.Scope,
    MessageRecipientFilter? RecipientFilter = null,
    IReadOnlyCollection<Guid>? RecipientUserIds = null);

public sealed record MessageRecipientFilter(
    Guid? CollegeId = null,
    string? Role = null,
    Guid? AdministrativeClassId = null,
    Guid? TeachingTaskId = null,
    string? Keyword = null);

public enum MessageRecipientMode
{
    Scope = 1,
    Filtered = 2,
    Selected = 3
}

public sealed record RoleOption(string Value, string Label);

public sealed record SaveNotificationPreferenceRequest(
    bool EmailEnabled,
    bool WebPushEnabled,
    bool QuietHoursEnabled,
    int QuietStartMinute,
    int QuietEndMinute,
    [Required, StringLength(100)] string TimeZoneId,
    [StringLength(20)] string? DeliveryCulture = null);

public sealed record SaveWebPushSubscriptionRequest(
    [Required, StringLength(2000)] string Endpoint,
    [Required, StringLength(200)] string P256dh,
    [Required, StringLength(100)] string Auth,
    DateTime? ExpiresAt);
