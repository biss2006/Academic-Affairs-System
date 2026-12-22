using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Theses.Contracts;

public sealed record ThesisTopicRequest([Required, MaxLength(200)] string Title, [Required, MaxLength(4000)] string Requirements,
    [Range(1, 100)] int Capacity, Guid? Revision = null);
public sealed record ThesisSelectionRequest(Guid Revision, Guid? TopicId, Guid AdvisorId,
    [MaxLength(200)] string? Title, [Required, MaxLength(4000)] string Statement);
