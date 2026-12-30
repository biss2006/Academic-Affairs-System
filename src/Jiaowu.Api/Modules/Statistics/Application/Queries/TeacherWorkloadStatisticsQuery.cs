using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed class TeacherWorkloadStatisticsQuery(Guid? academicTermId, Guid? collegeId)
    : StatisticsQuery("teacher-workload", collegeId, "Exports.Statistics.TeacherWorkload")
{
    protected override string[] Filters => [KeyPart(academicTermId)];

    internal override async Task<StatisticsReport> LoadAsync(
        AppDbContext db, Guid? effectiveCollegeId, CancellationToken cancellationToken)
    {
        var tasks = await db.TeachingTaskTeachers.AsNoTracking()
            .Where(tt => academicTermId == null || tt.TeachingTask!.AcademicTermId == academicTermId)
            .Where(tt => effectiveCollegeId == null || tt.Teacher!.CollegeId == effectiveCollegeId)
            .Select(tt => new
            {
                tt.TeacherId,
                TeacherName = tt.Teacher!.Name,
                tt.Teacher.TeacherNumber,
                tt.IsPrimary,
                CollegeName = tt.Teacher.College!.Name,
                tt.Teacher.Title,
                CourseId = tt.TeachingTask!.CourseId,
                tt.TeachingTask.WeeklyHours,
                tt.TeachingTask.StartWeek,
                tt.TeachingTask.EndWeek,
            })
            .ToListAsync(cancellationToken);

        // compute workload per teacher
        var byTeacher = tasks
            .GroupBy(x => new { x.TeacherId, x.TeacherName, x.TeacherNumber, x.CollegeName, x.Title })
            .Select(g => new
            {
                teacherId = g.Key.TeacherId,
                teacherName = g.Key.TeacherName,
                teacherNumber = g.Key.TeacherNumber,
                collegeName = g.Key.CollegeName,
                title = g.Key.Title ?? "-",
                totalHours = g.Sum(x => x.WeeklyHours * (x.EndWeek - x.StartWeek + 1)),
                courseCount = g.Select(x => x.CourseId).Distinct().Count(),
                taskCount = g.Count(),
                weeklyHours = (int)Math.Round(g.Average(x => x.WeeklyHours * (g.Count(y => y.CourseId == x.CourseId) > 0 ? 1 : 1))),
            })
            .OrderByDescending(x => x.totalHours)
            .ToList();

        var byCollege = byTeacher
            .GroupBy(x => x.collegeName)
            .Select(g => new
            {
                collegeName = g.Key,
                totalHours = g.Sum(x => x.totalHours),
                teacherCount = g.Count(),
                avgHoursPerTeacher = (int)Math.Round(g.Average(x => (double)x.totalHours)),
            })
            .OrderByDescending(x => x.totalHours)
            .ToList();

        var byTitle = byTeacher
            .GroupBy(x => x.title)
            .Select(g => new
            {
                title = g.Key,
                teacherCount = g.Count(),
                avgHours = (int)Math.Round(g.Average(x => (double)x.totalHours)),
            })
            .OrderByDescending(x => x.teacherCount)
            .ToList();

        var data = new
        {
            byTeacher,
            byCollege,
            byTitle,
            totals = new
            {
                totalTeachers = byTeacher.Count,
                totalHours = byTeacher.Sum(x => x.totalHours),
                avgHoursPerTeacher = byTeacher.Count > 0 ? (int)Math.Round(byTeacher.Average(x => (double)x.totalHours)) : 0,
            }
        };

        return new StatisticsReport(data, () => new()
        {
            { SharedResourceText.Get("Exports.Statistics.TeacherDetails"), data.byTeacher.Select(x => new object?[] { x.teacherName, x.teacherNumber, x.collegeName, x.title, x.totalHours, x.courseCount, x.taskCount }) },
            { SharedResourceText.Get("Exports.Statistics.CollegeSummary"), data.byCollege.Select(x => new object?[] { x.collegeName, x.totalHours, x.teacherCount, x.avgHoursPerTeacher }) },
            { SharedResourceText.Get("Exports.Statistics.TeacherTitle"), data.byTitle.Select(x => new object?[] { x.title, x.avgHours, x.teacherCount }) },
        });
    }
}
