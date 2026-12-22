using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Theses.Contracts;

public sealed record ThesisReviewerAssignment(Guid ReviewerId, Guid Revision);
public sealed record ThesisDefensePanelRequest([Required, MaxLength(120)] string Name, DateTimeOffset StartsAt,
    [Required, MaxLength(200)] string Location, Guid ChairId, [Required, MaxLength(12)] Guid[] MemberIds, Guid Revision = default);
public sealed record ThesisDefenseSchedule(Guid PanelId, Guid Revision);
public sealed record ThesisDefenseResult(ThesisDefenseDecision Decision, decimal? Score, [MaxLength(1000)] string? Note, Guid Revision);
public sealed record ThesisResultRevision(Guid Id, Guid Revision);
public sealed record ThesisPublishRequest([Required, MinLength(1), MaxLength(50)] ThesisResultRevision[] Results);
