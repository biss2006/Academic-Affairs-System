using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Contracts;

internal interface IStatusReviewEffects
{
    string WaitlistCancellationReason { get; }
    void Record(Guid actorId, StudentStatusChange change, bool approved, string? comment, DateTime reviewedAt);
    void RecordReceivingCollege(Guid actorId, StudentStatusChange change, Guid collegeId, bool approved, string? comment);
    Task PromoteAsync(HashSet<Guid> releasedOfferingIds, CancellationToken token);
}
