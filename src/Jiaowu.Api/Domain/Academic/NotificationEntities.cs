using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class Notification : EntityBase
{
    public Guid UserId { get; set; }
    public required string Title { get; set; }
    public required string Content { get; set; }
    public NotificationCategory Category { get; set; } = NotificationCategory.General;
    public bool IsRead { get; set; }
    public string? LinkUrl { get; set; }
    public Guid? MessageDispatchId { get; set; }
    public MessageDispatch? MessageDispatch { get; set; }
    public DateTime? ExternalDeliveryPlannedAt { get; set; }
    public ICollection<NotificationDelivery> Deliveries { get; set; } = [];
    public ICollection<NotificationTranslation> Translations { get; set; } = [];
}

public sealed class NotificationTranslation
{
    public Guid NotificationId { get; set; }
    public required string Culture { get; set; }
    public required string Title { get; set; }
    public required string Content { get; set; }
}

public sealed class NotificationPreference : EntityBase
{
    public Guid UserId { get; set; }
    public bool EmailEnabled { get; set; }
    public bool WebPushEnabled { get; set; }
    public bool QuietHoursEnabled { get; set; }
    public int QuietStartMinute { get; set; } = 22 * 60;
    public int QuietEndMinute { get; set; } = 7 * 60;
    public string TimeZoneId { get; set; } = "Asia/Shanghai";
    public string? DeliveryCulture { get; set; }
}

public sealed class WebPushSubscription : EntityBase
{
    public Guid UserId { get; set; }
    public required string Endpoint { get; set; }
    public required string EndpointHash { get; set; }
    public required string P256dh { get; set; }
    public required string Auth { get; set; }
    public string? UserAgent { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
    public ICollection<NotificationDelivery> Deliveries { get; set; } = [];
}

public sealed class NotificationDelivery : EntityBase
{
    public Guid NotificationId { get; set; }
    public Notification? Notification { get; set; }
    public Guid UserId { get; set; }
    public NotificationChannel Channel { get; set; }
    public Guid? WebPushSubscriptionId { get; set; }
    public WebPushSubscription? WebPushSubscription { get; set; }
    public required string TargetKey { get; set; }
    public NotificationDeliveryState State { get; set; } =
        NotificationDeliveryState.Pending;
    public int AttemptCount { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string? ProviderMessageId { get; set; }
    public string? LastError { get; set; }
}

public enum NotificationChannel
{
    Email = 1,
    WebPush = 2
}

public enum NotificationDeliveryState
{
    Pending = 1,
    Processing = 2,
    Delivered = 3,
    Failed = 4,
    Suppressed = 5
}

public sealed class MessageDispatch : EntityBase
{
    public Guid SenderUserId { get; set; }
    public required string SenderName { get; set; }
    public required string Title { get; set; }
    public required string Content { get; set; }
    public NotificationCategory Category { get; set; } = NotificationCategory.General;
    public MessageAudienceType AudienceType { get; set; }
    public Guid? AudienceId { get; set; }
    public required string AudienceName { get; set; }
    public int RecipientCount { get; set; }
    public string? LinkUrl { get; set; }
    public ICollection<Notification> Notifications { get; set; } = [];
}

public enum NotificationCategory
{
    General = 1,
    Approval = 2,
    Schedule = 3,
    Grade = 4,
    Attendance = 5,
    CourseSelection = 6,
    Warning = 7
}

public enum MessageAudienceType
{
    School = 1,
    College = 2,
    TeachingTask = 3,
    Custom = 4
}
