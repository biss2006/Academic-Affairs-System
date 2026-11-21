using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.System;

public sealed class NotificationSystemSetting : EntityBase
{
    public bool EmailEnabled { get; set; }
    [MaxLength(320)] public required string EmailFromAddress { get; set; }
    [MaxLength(100)] public required string EmailFromName { get; set; }
    public int MaxAttempts { get; set; }
}
