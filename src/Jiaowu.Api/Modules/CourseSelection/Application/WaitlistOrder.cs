using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application;

internal static class WaitlistOrder
{
    public static IOrderedQueryable<CourseEnrollment> Ordered(IQueryable<CourseEnrollment> source) =>
        source.OrderBy(x => x.WaitlistedAt).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id);

    public static async Task<Dictionary<Guid, int>> PositionsAsync(
        AppDbContext db, IReadOnlyCollection<Guid> offeringIds, Guid studentId, CancellationToken cancellationToken)
    {
        var queue = db.CourseEnrollments.AsNoTracking()
            .Where(x => x.Status == CourseEnrollmentStatus.Waitlisted)
            .WhereIn(offeringIds, x => x.CourseSelectionOfferingId);
        // Use persisted timestamps so database precision cannot shift a newly joined student's rank.
        var positions = await queue.Where(x => x.StudentId == studentId)
            .Select(x => new
            {
                x.CourseSelectionOfferingId,
                Position = 1 + db.CourseEnrollments.Count(other =>
                    other.CourseSelectionOfferingId == x.CourseSelectionOfferingId &&
                    other.Status == CourseEnrollmentStatus.Waitlisted &&
                    (other.WaitlistedAt < x.WaitlistedAt ||
                     other.WaitlistedAt == null && x.WaitlistedAt != null ||
                     other.WaitlistedAt == x.WaitlistedAt && other.CreatedAt < x.CreatedAt))
            })
            .ToDictionaryAsync(x => x.CourseSelectionOfferingId, x => x.Position, cancellationToken);

        // Resolve exact ties using the provider's GUID ordering, as used during promotion.
        var tied = Ordered(queue.Where(x => queue.Any(mine =>
            mine.StudentId == studentId && mine.CourseSelectionOfferingId == x.CourseSelectionOfferingId &&
            mine.WaitlistedAt == x.WaitlistedAt && mine.CreatedAt == x.CreatedAt)));
        var resolved = new HashSet<Guid>();
        await foreach (var row in tied.Select(x => new { x.CourseSelectionOfferingId, x.StudentId })
            .AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (row.StudentId == studentId) resolved.Add(row.CourseSelectionOfferingId);
            else if (!resolved.Contains(row.CourseSelectionOfferingId) && positions.ContainsKey(row.CourseSelectionOfferingId))
                positions[row.CourseSelectionOfferingId]++;
        }
        return positions;
    }
}
