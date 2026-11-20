using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class StudentDisciplineType : EntityBase
{
    public required string Name { get; set; }
    public bool IsEnabled { get; set; } = true;
}

// A decision keeps its original contents after approval. Subsequent actions
// are recorded separately so that the original decision remains traceable.
public sealed class StudentDiscipline : EntityBase
{
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public required string DisciplineType { get; set; }
    public required string Facts { get; set; }
    public required string Basis { get; set; }
    public required string DecisionNumber { get; set; }
    public required string DecisionAuthority { get; set; }
    public DateOnly DecisionDate { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public StudentDisciplineState State { get; set; } = StudentDisciplineState.Draft;
    public Guid CreatedByUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public ICollection<StudentDisciplineEvent> Events { get; set; } = [];
}

public sealed class StudentDisciplineEvent : EntityBase
{
    public Guid StudentDisciplineId { get; set; }
    public StudentDiscipline? StudentDiscipline { get; set; }
    public StudentDisciplineState FromState { get; set; }
    public StudentDisciplineState ToState { get; set; }
    public Guid ActorUserId { get; set; }
    public DateTime OccurredAt { get; set; }
    public string? Comment { get; set; }
    public string? SnapshotJson { get; set; }
}

public enum StudentDisciplineState
{
    Draft = 1,
    Submitted = 2,
    CollegeApproved = 3,
    Effective = 4,
    Rejected = 5,
    Withdrawn = 6,
    Lifted = 7,
    Revoked = 8
}
