using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Notifications.Contracts;

public sealed record NotificationSettingsRequest(bool EmailEnabled,
    [StringLength(320)] string? EmailFromAddress,
    [StringLength(100)] string? EmailFromName,
    [Range(1, 20)] int MaxAttempts);
