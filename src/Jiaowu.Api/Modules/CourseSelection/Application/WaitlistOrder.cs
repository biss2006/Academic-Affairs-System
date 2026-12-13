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
        return await CalculateAsync(db, queue, queue.Where(x => x.StudentId == studentId),
            byOffering: true, cancellationToken);
    }

    public static Task<Dictionary<Guid, int>> RosterPositionsAsync(
        AppDbContext db, Guid offeringId, Guid[] ids, CancellationToken cancellationToken)
    {
        var queue = db.CourseEnrollments.AsNoTracking().Where(x =>
            x.CourseSelectionOfferingId == offeringId && x.Status == CourseEnrollmentStatus.Waitlisted);
        return CalculateAsync(db, queue, queue.WhereIn(ids, x => x.Id), byOffering: false, cancellationToken);
    }

    private static async Task<Dictionary<Guid, int>> CalculateAsync(
        AppDbContext db, IQueryable<CourseEnrollment> queue, IQueryable<CourseEnrollment> targets,
        bool byOffering, CancellationToken cancellationToken)
    {
        // Use persisted timestamps so database precision cannot shift a newly joined student's rank.
        var positions = await targets
            .Select(x => new
            {
                x.Id, x.CourseSelectionOfferingId,
                Position = 1 + db.CourseEnrollments.Count(other =>
                    other.CourseSelectionOfferingId == x.CourseSelectionOfferingId &&
                    other.Status == CourseEnrollmentStatus.Waitlisted &&
                    (other.WaitlistedAt < x.WaitlistedAt ||
                     other.WaitlistedAt == null && x.WaitlistedAt != null ||
                     other.WaitlistedAt == x.WaitlistedAt && other.CreatedAt < x.CreatedAt))
            })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        // Resolve exact ties using the provider's GUID ordering, as used during promotion.
        var tied = Ordered(queue.Where(x => targets.Any(mine =>
            mine.CourseSelectionOfferingId == x.CourseSelectionOfferingId &&
            mine.WaitlistedAt == x.WaitlistedAt && mine.CreatedAt == x.CreatedAt)));
        var result = new Dictionary<Guid, int>();
        var offsets = new Dictionary<(Guid OfferingId, DateTime? WaitlistedAt, DateTime CreatedAt), int>();
        await foreach (var row in tied.Select(x => new { x.Id, x.CourseSelectionOfferingId, x.WaitlistedAt, x.CreatedAt })
            .AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            var group = (row.CourseSelectionOfferingId, row.WaitlistedAt, row.CreatedAt);
            var offset = offsets.GetValueOrDefault(group);
            if (positions.TryGetValue(row.Id, out var target))
                result[byOffering ? row.CourseSelectionOfferingId : row.Id] = target.Position + offset;
            offsets[group] = offset + 1;
        }
        return result;
    }
}
