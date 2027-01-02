using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal sealed record DemandReport(int Total, int Enrolled, int Waiting, IReadOnlyList<DemandRow> Items);

internal sealed record DemandRow(string CourseCode, string CourseName, string TaskNumber, int Capacity,
    int Enrolled, int Waiting, int TaskCapacity, int? RoomCapacity, int ExtraSeats, string Advice);

internal sealed class SelectionDemand(AppDbContext db, EnrollmentAccess access)
{
    public const int ExportLimit = 10000;
    public const int PageSize = 20;

    internal IQueryable<CourseSelectionOffering> Offerings(Guid roundId, bool waitingOnly)
    {
        var offerings = access.ScopedOfferings().AsNoTracking().Where(x => x.CourseSelectionRoundId == roundId);
        return waitingOnly
            ? offerings.Where(x => x.Enrollments.Any(e => e.Status == CourseEnrollmentStatus.Waitlisted))
            : offerings;
    }

    internal sealed record DemandInput(string Code, string Name, string TaskNumber, int Capacity, int Enrolled,
        int Waiting, int TaskCapacity, bool Flexible, bool HasTeacher, int? RoomCapacity);

    internal IQueryable<DemandInput> Ranked(IQueryable<CourseSelectionOffering> offerings, int? page)
    {
        var query = offerings.Select(x => new
        {
            Offering = x,
            Enrolled = x.Enrollments.Count(e => e.Status == CourseEnrollmentStatus.Enrolled),
            Waiting = x.Enrollments.Count(e => e.Status == CourseEnrollmentStatus.Waitlisted)
        });
        return query.OrderByDescending(x => x.Waiting).ThenByDescending(x => x.Enrolled)
            .ThenBy(x => x.Offering.TeachingTask!.TaskNumber).ThenBy(x => x.Offering.Id)
            .Skip(((page ?? 1) - 1) * PageSize).Take(page.HasValue ? PageSize : ExportLimit + 1)
            .Select(x => new DemandInput(
                x.Offering.TeachingTask!.Course!.Code, x.Offering.TeachingTask.Course.Name,
                x.Offering.TeachingTask.TaskNumber, x.Offering.Capacity, x.Enrolled, x.Waiting,
                x.Offering.TeachingTask.Capacity,
                x.Offering.TeachingTask.SchedulingMode == TeachingTaskSchedulingMode.Flexible,
                x.Offering.TeachingTask.Teachers.Any(),
                db.ScheduleEntries.Where(e => e.TeachingTaskId == x.Offering.TeachingTaskId &&
                    e.SchedulePlan!.AcademicTermId == x.Offering.CourseSelectionRound!.AcademicTermId &&
                    e.SchedulePlan.Status == SchedulePlanStatus.Published)
                    .Min(e => (int?)e.Classroom!.Capacity)
            ));
    }

    public async Task<DemandReport> ReadAsync(Guid roundId, bool waitingOnly, int? page, CancellationToken token)
    {
        var query = Offerings(roundId, waitingOnly);
        var total = await query.CountAsync(token);
        if (total == 0 || (page is null && total > ExportLimit)) return new(total, 0, 0, []);

        var totals = await query.SelectMany(x => x.Enrollments)
            .Where(e => e.Status == CourseEnrollmentStatus.Enrolled || e.Status == CourseEnrollmentStatus.Waitlisted)
            .GroupBy(e => e.Status).Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, token);

        var rows = await Ranked(query, page).ToListAsync(token);

        var items = rows.Select(x =>
        {
            var limit = Math.Min(x.TaskCapacity, x.RoomCapacity ?? x.TaskCapacity);
            var available = Math.Max(0, limit - x.Capacity);
            var reason = x.Enrolled > limit || x.Enrolled > x.Capacity ? "ReviewCapacity"
                : x.Waiting == 0 ? "NoQueue"
                : x.Enrolled < x.Capacity ? "ReviewQueue"
                : !x.HasTeacher ? "CheckTeacher"
                : !x.Flexible && x.RoomCapacity is null ? "CheckSchedule"
                : available == 0 ? "NewClass"
                : available < x.Waiting ? "Partial" : "Expand";
            var extra = reason is "Partial" or "Expand" ? Math.Min(x.Waiting, available) : 0;
            return new DemandRow(x.Code, x.Name, x.TaskNumber, x.Capacity, x.Enrolled, x.Waiting,
                x.TaskCapacity, x.RoomCapacity, extra, SharedResourceText.Get($"CourseSelection.Demand.{reason}"));
        }).ToArray();
        return new(total, totals.GetValueOrDefault(CourseEnrollmentStatus.Enrolled),
            totals.GetValueOrDefault(CourseEnrollmentStatus.Waitlisted), items);
    }

    public static byte[] Export(DemandReport report) => ExcelWorkbookHelper.Create(
        SharedResourceText.Get("Exports.FileNames.SelectionDemand"),
        TabularExport.LocalizeHeaders("CourseCode", "CourseName", "TeachingClass", "Capacity",
            "DemandEnrolled", "DemandWaiting", "DemandRate", "DemandMet", "DemandTask", "DemandRoom", "DemandExtra", "DemandAdvice"),
        report.Items.Select(x => new List<object?>
        {
            x.CourseCode, x.CourseName, x.TaskNumber, x.Capacity, x.Enrolled, x.Waiting,
            Percent(x.Enrolled + x.Waiting, x.Capacity), Percent(x.Enrolled, x.Enrolled + x.Waiting),
            x.TaskCapacity, x.RoomCapacity, x.ExtraSeats, x.Advice
        }));

    private static string Percent(int count, int total) => total > 0 ? ((decimal)count / total).ToString("P1") : "—";
}
