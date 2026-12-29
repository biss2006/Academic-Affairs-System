using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Grades.Contracts;

internal interface IEligibilityGradeChange
{
    // Stage changes in the caller's unit of work. A non-null resource key blocks the review.
    Task<string?> ApplyAsync(ExamEligibilityDecision decision, bool cancelled, CancellationToken ct);
}
