using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

public sealed record DegreeThesisSnapshot(Guid ProjectId, string? Title, decimal? Score, DateTime? PublishedAt, DegreeThesisStatus Status);

public static class DegreeThesisSnapshots
{
    public static async Task<Dictionary<Guid, DegreeThesisSnapshot>> LoadAsync(AppDbContext db, int graduationYear, int enrollmentYear, CancellationToken ct)
    {
        var rows = await db.GraduationThesisProjects.AsNoTracking()
            .Where(x => x.GraduationYear == graduationYear && x.Student!.EnrollmentYear == enrollmentYear)
            .Select(x => new {
                x.Id, x.StudentId, x.Title, x.Progress, x.ResultPublishedAt,
                Round = x.DefenseRounds.OrderByDescending(r => r.Round).Select(r => new { r.Decision, r.Score }).FirstOrDefault(),
                Archive = db.ThesisFinalSubmissions.Where(f => f.ProjectId == x.Id).OrderByDescending(f => f.Version)
                    .Select(f => (ThesisArchiveStatus?)f.Status).FirstOrDefault()
            }).ToListAsync(ct);
        return rows.ToDictionary(x => x.StudentId, x => {
            var published = x.Progress == ThesisProgress.Published && x.ResultPublishedAt.HasValue && x.Round?.Score.HasValue == true;
            var passed = x.Round?.Decision is ThesisDefenseDecision.Passed or ThesisDefenseDecision.Revise;
            var status = !published ? DegreeThesisStatus.Unpublished : !passed ? DegreeThesisStatus.NotPassed :
                x.Archive == ThesisArchiveStatus.Locked ? DegreeThesisStatus.Archived : DegreeThesisStatus.Passed;
            return new DegreeThesisSnapshot(x.Id, x.Title, published ? x.Round?.Score : null, published ? x.ResultPublishedAt : null, status);
        });
    }
}
