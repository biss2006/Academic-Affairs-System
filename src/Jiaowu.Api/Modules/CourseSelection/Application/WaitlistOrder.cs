using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application;

internal static class WaitlistOrder
{
    public static IOrderedQueryable<CourseEnrollment> Ordered(IQueryable<CourseEnrollment> source) =>
        source.OrderBy(x => x.WaitlistedAt).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id);

    public static Task<Dictionary<Guid, int>> PositionsAsync(
        AppDbContext db, IReadOnlyCollection<Guid> offeringIds, Guid studentId, CancellationToken cancellationToken)
    {
        var targets = db.CourseEnrollments.AsNoTracking()
            .Where(x => x.Status == CourseEnrollmentStatus.Waitlisted && x.StudentId == studentId)
            .WhereIn(offeringIds, x => x.CourseSelectionOfferingId);
        return Ranked(db, targets).ToDictionaryAsync(x => x.OfferingId, x => x.Position, cancellationToken);
    }

    public static Task<Dictionary<Guid, int>> RosterPositionsAsync(
        AppDbContext db, Guid offeringId, Guid[] ids, CancellationToken cancellationToken)
    {
        var targets = db.CourseEnrollments.AsNoTracking()
            .Where(x => x.CourseSelectionOfferingId == offeringId && x.Status == CourseEnrollmentStatus.Waitlisted)
            .WhereIn(ids, x => x.Id);
        return Ranked(db, targets).ToDictionaryAsync(x => x.Id, x => x.Position, cancellationToken);
    }

    internal sealed record Rank(Guid Id, Guid OfferingId, int Position);

    // Match Ordered using persisted timestamps and the database's GUID ordering, including exact ties.
    internal static IQueryable<Rank> Ranked(AppDbContext db, IQueryable<CourseEnrollment> targets) =>
        targets.Select(x => new Rank(x.Id, x.CourseSelectionOfferingId,
            1 + db.CourseEnrollments.Count(other =>
                other.CourseSelectionOfferingId == x.CourseSelectionOfferingId &&
                other.Status == CourseEnrollmentStatus.Waitlisted &&
                (other.WaitlistedAt < x.WaitlistedAt ||
                 other.WaitlistedAt == null && x.WaitlistedAt != null ||
                 other.WaitlistedAt == x.WaitlistedAt &&
                    (other.CreatedAt < x.CreatedAt ||
                     other.CreatedAt == x.CreatedAt && other.Id.CompareTo(x.Id) < 0)))));
}
