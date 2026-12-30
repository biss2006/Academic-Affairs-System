using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed class ClassroomUtilizationStatisticsQuery(Guid? academicTermId, Guid? buildingId, Guid? campusId)
    : StatisticsQuery("classroom-utilization", null, "Exports.Statistics.ClassroomUtilization")
{
    protected override string[] Filters => [KeyPart(academicTermId), KeyPart(buildingId), KeyPart(campusId)];

    internal override async Task<StatisticsReport> LoadAsync(
        AppDbContext db, Guid? effectiveCollegeId, CancellationToken cancellationToken)
    {
        // Find published schedule plan
        var planQuery = db.SchedulePlans.AsNoTracking()
            .Where(p => p.Status == SchedulePlanStatus.Published);
        if (academicTermId.HasValue)
            planQuery = planQuery.Where(p => p.AcademicTermId == academicTermId);

        var plan = await planQuery
            .OrderByDescending(p => p.PublishedAt)
            .Select(p => new { p.Id, p.AcademicTermId })
            .FirstOrDefaultAsync(cancellationToken);

        // classroom filter
        var classroomsQuery = db.Classrooms.AsNoTracking()
            .Where(c => buildingId == null || c.BuildingId == buildingId)
            .Where(c => campusId == null || c.Building!.CampusId == campusId);

        var classroomIds = await classroomsQuery.Select(c => c.Id).ToListAsync(cancellationToken);
        var totalClassrooms = classroomIds.Count;

        if (plan == null || totalClassrooms == 0)
        {
            var empty = new
            {
                byBuilding = Array.Empty<object>(),
                byDayOfWeek = Array.Empty<object>(),
                byTimeSlot = Array.Empty<object>(),
                byClassroomType = Array.Empty<object>(),
                byCampus = Array.Empty<object>(),
                totals = new { totalClassrooms, overallUtilizationRate = 0.0 }
            };
            return new StatisticsReport(empty, () => new()
            {
                { SharedResourceText.Get("Exports.Statistics.ByBuilding"), [] },
                { SharedResourceText.Get("Exports.Statistics.ByWeekday"), [] },
                { SharedResourceText.Get("Exports.Statistics.ByPeriod"), [] },
                { SharedResourceText.Get("Exports.Statistics.ClassroomType"), [] },
                { SharedResourceText.Get("Exports.Statistics.ByCampus"), [] },
            });
        }

        // get entries
        var entries = await db.ScheduleEntries.AsNoTracking()
            .Where(e => e.SchedulePlanId == plan.Id)
            .Where(e => e.ClassroomId != null)
            .WhereIn(classroomIds, e => e.ClassroomId!.Value)
            .Select(e => new
            {
                e.ClassroomId,
                e.DayOfWeek,
                e.StartPeriod,
                e.PeriodCount,
                BuildingName = e.Classroom!.Building!.Name,
                ClassroomType = e.Classroom.RoomType,
                CampusName = e.Classroom.Building.Campus!.Name,
                e.Classroom.BuildingId,
                CampusId = e.Classroom.Building.CampusId,
            })
            .ToListAsync(cancellationToken);

        // max periods per day from time slots
        var maxPeriods = await db.ScheduleTimeSlots.AsNoTracking()
            .Where(s => s.AcademicTermId == plan.AcademicTermId && s.IsEnabled)
            .Select(s => s.PeriodNumber)
            .Distinct()
            .CountAsync(cancellationToken);
        if (maxPeriods == 0) maxPeriods = 10;

        int totalAvailableSlots = totalClassrooms * 5 * maxPeriods;
        int totalUsedSlots = entries.Sum(e => e.PeriodCount);
        double overallRate = totalAvailableSlots > 0 ? Math.Round((double)totalUsedSlots / totalAvailableSlots, 4) : 0;

        // by building
        var byBuilding = entries
            .GroupBy(e => new { e.BuildingId, e.BuildingName })
            .Select(g => new
            {
                buildingName = g.Key.BuildingName,
                usedSlots = g.Sum(e => e.PeriodCount),
                // count distinct classrooms in this building used or available
            })
            .ToList();

        // better: compute per building
        var classroomsByBuilding = await classroomsQuery
            .GroupBy(c => new { c.BuildingId, BuildingName = c.Building!.Name })
            .Select(g => new { g.Key.BuildingId, g.Key.BuildingName, count = g.Count() })
            .ToListAsync(cancellationToken);

        var byBuildingResult = classroomsByBuilding.Select(b =>
        {
            var used = entries.Where(e => e.BuildingId == b.BuildingId).Sum(e => e.PeriodCount);
            int available = b.count * 5 * maxPeriods;
            return new
            {
                buildingName = b.BuildingName,
                totalClassrooms = b.count,
                utilizationRate = available > 0 ? Math.Round((double)used / available, 4) : 0,
                totalUsedPeriods = used,
                totalAvailablePeriods = available
            };
        }).OrderByDescending(x => x.utilizationRate).ToList();

        // by day of week
        var dayLabels = new[] { "", SharedResourceText.Get("Statistics.Labels.Monday"), SharedResourceText.Get("Statistics.Labels.Tuesday"), SharedResourceText.Get("Statistics.Labels.Wednesday"), SharedResourceText.Get("Statistics.Labels.Thursday"), SharedResourceText.Get("Statistics.Labels.Friday"), SharedResourceText.Get("Statistics.Labels.Saturday"), SharedResourceText.Get("Statistics.Labels.Sunday") };
        int dailyAvailable = totalClassrooms * maxPeriods;
        var byDayOfWeek = Enumerable.Range(1, 7).Select(day =>
        {
            var used = entries.Where(e => e.DayOfWeek == day).Sum(e => e.PeriodCount);
            return new
            {
                day,
                dayLabel = day < dayLabels.Length ? dayLabels[day] : SharedResourceText.Get("Statistics.Labels.NumberedDay", day),
                utilizationRate = dailyAvailable > 0 ? Math.Round((double)used / dailyAvailable, 4) : 0
            };
        }).ToList();

        // by time slot
        var byTimeSlot = Enumerable.Range(1, maxPeriods).Select(period =>
        {
            int periodAvailable = totalClassrooms * 5; // 5 days
            var used = entries.Where(e => e.StartPeriod <= period && period < e.StartPeriod + e.PeriodCount).Sum(_ => 1);
            return new
            {
                period,
                utilizationRate = periodAvailable > 0 ? Math.Round((double)used / periodAvailable, 4) : 0
            };
        }).ToList();

        // by classroom type
        var byClassroomTypeResult = await classroomsQuery
            .GroupBy(c => c.RoomType)
            .Select(g => new { roomType = g.Key, count = g.Count() })
            .ToListAsync(cancellationToken);

        var byClassroomType = byClassroomTypeResult.Select(ct =>
        {
            var typeClassroomIds = entries.Where(e => e.ClassroomType == ct.roomType).Select(e => e.ClassroomId).Distinct().Count();
            var used = entries.Where(e => e.ClassroomType == ct.roomType).Sum(e => e.PeriodCount);
            int available = ct.count * 5 * maxPeriods;
            return new
            {
                roomType = ct.roomType,
                count = ct.count,
                utilizationRate = available > 0 ? Math.Round((double)used / available, 4) : 0
            };
        }).ToList();

        // by campus
        var byCampus = await classroomsQuery
            .GroupBy(c => c.Building!.Campus!.Name)
            .Select(g => new { campusName = g.Key, count = g.Count() })
            .ToListAsync(cancellationToken);

        var byCampusResult = byCampus.Select(c =>
        {
            var used = entries.Where(e => e.CampusName == c.campusName).Sum(e => e.PeriodCount);
            int available = c.count * 5 * maxPeriods;
            return new
            {
                c.campusName,
                utilizationRate = available > 0 ? Math.Round((double)used / available, 4) : 0
            };
        }).OrderByDescending(x => x.utilizationRate).ToList();

        var data = new
        {
            byBuilding = byBuildingResult,
            byDayOfWeek,
            byTimeSlot,
            byClassroomType,
            byCampus = byCampusResult,
            totals = new { totalClassrooms, overallUtilizationRate = overallRate }
        };

        return new StatisticsReport(data, () => new()
        {
            { SharedResourceText.Get("Exports.Statistics.ByBuilding"), data.byBuilding.Select(x => new object?[] { x.buildingName, x.totalClassrooms, x.utilizationRate, x.totalUsedPeriods, x.totalAvailablePeriods }) },
            { SharedResourceText.Get("Exports.Statistics.ByWeekday"), data.byDayOfWeek.Select(x => new object?[] { x.dayLabel, x.utilizationRate }) },
            { SharedResourceText.Get("Exports.Statistics.ByPeriod"), data.byTimeSlot.Select(x => new object?[] { x.period, x.utilizationRate }) },
            { SharedResourceText.Get("Exports.Statistics.ClassroomType"), data.byClassroomType.Select(x => new object?[] { x.roomType, x.count, x.utilizationRate }) },
            { SharedResourceText.Get("Exports.Statistics.ByCampus"), data.byCampus.Select(x => new object?[] { x.campusName, x.utilizationRate }) },
        });
    }
}
