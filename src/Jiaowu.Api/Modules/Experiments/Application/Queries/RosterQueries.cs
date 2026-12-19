using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Experiments.Application.Queries;

internal sealed class RosterQueries(
    AppDbContext db, ExperimentAccess access)
{
    public async Task<ExperimentResult> GetParticipants(
        Guid id,
        CancellationToken cancellationToken)
    {
        var session = await db.ExperimentSessions.AsNoTracking()
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Course)
            .Include(x => x.ExperimentProject)
            .ThenInclude(x => x!.TeachingTask)
            .ThenInclude(x => x!.Teachers)
            .ThenInclude(x => x.Teacher)
            .Include(x => x.Instructors)
            .ThenInclude(x => x.Teacher)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return ExperimentResult.Missing();
        if (!access.CanManageSession(session)) return ExperimentResult.Forbidden();

        if (session.ExperimentProject!.ArrangementMode ==
            ExperimentArrangementMode.Centralized)
        {
            var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(
                db,
                [session.ExperimentProject.TeachingTaskId],
                cancellationToken);
            return ExperimentResult.Found(roster.Select(x => new
            {
                x.StudentId,
                x.StudentNumber,
                x.Name,
                x.ClassName,
                ParticipationType = "Centralized"
            }));
        }

        return ExperimentResult.Found(await db.ExperimentBookings.AsNoTracking()
            .Where(x =>
                x.ExperimentSessionId == id &&
                x.Status == ExperimentBookingStatus.Booked)
            .OrderBy(x => x.Student!.StudentNumber)
            .Select(x => new
            {
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                ParticipationType = "Booked",
                x.BookedAt
            })
            .ToListAsync(cancellationToken));
    }

    public async Task<ExperimentResult> GetProxyBookingStudents(
        Guid id,
        string? keyword,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 20)
    {
        var session = await access.LoadManagedSessionAsync(id, cancellationToken);
        if (session is null) return ExperimentResult.Missing();
        if (!access.CanManageSession(session)) return ExperimentResult.Forbidden();
        if (session.ExperimentProject!.ArrangementMode != ExperimentArrangementMode.SelfScheduled)
            return ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Enrollment.CentralizedNoProxyBooking"));

        var bookedStudentIds = await db.ExperimentBookings.AsNoTracking()
            .Where(x => x.ExperimentProjectId == session.ExperimentProjectId &&
                        x.Status == ExperimentBookingStatus.Booked)
            .Select(x => x.StudentId)
            .ToListAsync(cancellationToken);
        var normalizedKeyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
        var roster = await TeachingTaskRosterQuery.LoadForTasksAsync(
            db, [session.ExperimentProject.TeachingTaskId], cancellationToken);
        var filtered = roster
            .Where(x => !bookedStudentIds.Contains(x.StudentId))
            .Where(x => normalizedKeyword is null ||
                        x.StudentNumber.Contains(normalizedKeyword) ||
                        x.Name.Contains(normalizedKeyword) ||
                        x.ClassName.Contains(normalizedKeyword))
            .OrderBy(x => x.StudentNumber)
            .ThenBy(x => x.StudentId)
            .ToArray();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var items = filtered.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.StudentId, x.StudentNumber, x.Name, x.ClassName })
            .Cast<object>().ToArray();
        return ExperimentResult.Found(new PagedResult<object>(items, filtered.Length, page, pageSize));
    }
}
