using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Domain.Academic;

[Index(nameof(IsPublished), nameof(StartsAt), nameof(EndsAt))]
public sealed class PortalAnnouncement : EntityBase
{
    [MaxLength(120)] public required string Title { get; set; }
    [MaxLength(10000)] public required string Content { get; set; }
    [MaxLength(32)] public required string Category { get; set; }
    [MaxLength(120)] public required string Publisher { get; set; }
    public bool IsRichText { get; set; }
    public bool IsPublished { get; set; }
    public bool IsPinned { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
}
