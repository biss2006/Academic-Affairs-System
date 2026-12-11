using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public enum ThesisTopicStatus { Pending, Returned, Approved }
public enum ThesisSelectionStatus { Pending, Accepted, Rejected, Withdrawn, Confirmed }

public sealed class ThesisTopic : EntityBase
{
    public Guid BatchId { get; set; }
    public GraduationThesisBatch? Batch { get; set; }
    public Guid AdvisorId { get; set; }
    public Teacher? Advisor { get; set; }
    public required string Title { get; set; }
    public required string Requirements { get; set; }
    public int Capacity { get; set; }
    public ThesisTopicStatus Status { get; set; }
    public string? ReviewNote { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}

public sealed class ThesisSelectionApplication : EntityBase
{
    public Guid ProjectId { get; set; }
    public GraduationThesisProject? Project { get; set; }
    public Guid? TopicId { get; set; }
    public ThesisTopic? Topic { get; set; }
    public Guid AdvisorId { get; set; }
    public Teacher? Advisor { get; set; }
    public required string Title { get; set; }
    public required string Statement { get; set; }
    public ThesisSelectionStatus Status { get; set; }
    public string? AdvisorNote { get; set; }
    public string? CollegeNote { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}
