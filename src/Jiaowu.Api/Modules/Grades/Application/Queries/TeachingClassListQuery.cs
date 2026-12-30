using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Infrastructure.Auth;
using static Jiaowu.Api.Modules.Grades.Application.AnalyticsResult;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed class TeachingClassListQuery(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly AnalyticsAccess access = new(db, currentUserDataScope);

    public async Task<AnalyticsResult> GetTeachingClasses(
        Guid? academicTermId,
        string? keyword,
        Guid? collegeId = null,
        string? teacherKeyword = null,
        bool? riskOnly = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();

        var source = db.TeachingTaskGradeStatistics.AsNoTracking()
            .Where(x => access.VisibleTeachingTasks().Any(task => task.Id == x.TeachingTaskId));
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        if (collegeId.HasValue)
            source = source.Where(x => x.TeachingTask!.Course!.CollegeId == collegeId.Value);
        if (keyword is not null)
            source = source.Where(x =>
                x.TeachingTask!.TaskNumber.Contains(keyword) ||
                x.TeachingTask.Name.Contains(keyword) ||
                x.TeachingTask.Course!.Code.Contains(keyword) ||
                x.TeachingTask.Course.Name.Contains(keyword));
        if (!string.IsNullOrWhiteSpace(teacherKeyword))
        {
            teacherKeyword = teacherKeyword.Trim();
            source = source.Where(x => x.TeachingTask!.Teachers.Any(item =>
                item.Teacher!.Name.Contains(teacherKeyword) ||
                item.Teacher.TeacherNumber.Contains(teacherKeyword)));
        }
        if (riskOnly == true)
            source = source.Where(x => x.PassRate < 60 || x.AverageScore < 60);

        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderByDescending(x => x.TeachingTask!.AcademicTerm!.StartDate)
            .ThenBy(x => x.TeachingTask!.Course!.Code)
            .ThenBy(x => x.TeachingTask!.TaskNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.GradeSheetId,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                TermName = x.TeachingTask.AcademicTerm!.Name,
                x.AcademicTermId,
                TeacherNames = x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ClassNames = x.TeachingTask.Classes
                    .Select(item => item.AdministrativeClass!.Name),
                x.StudentCount,
                x.AverageScore,
                x.PassRate,
                x.ExcellentRate,
                x.CalculatedAt
            })
            .ToListAsync(cancellationToken);

        return new Data(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }
}
