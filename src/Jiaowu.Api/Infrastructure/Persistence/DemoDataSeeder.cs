using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DemoDataSeeder(
    AppDbContext db,
    IAppCache cache,
    ILogger<DemoDataSeeder> logger)
{
    // MySql.EntityFrameworkCore 10 cannot type-map parameterized primitive
    // collections, so membership in definition/ID sets is checked after loading.
    private const int Grade = 2026;
    private const int ClassesPerMajor = 2;
    private const int StudentsPerClass = 35;
    private const int TeachersPerCollege = 8;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var executionStrategy = db.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            await EnsureDatabaseIsEmptyAsync(cancellationToken);

            var campus = new Campus
            {
                Code = "MAIN",
                Name = "主校区",
                Address = "大学路 1 号"
            };
            db.Campuses.Add(campus);
            await db.SaveChangesAsync(cancellationToken);

            await SeedAcademicTermAsync(cancellationToken);
            await SeedClassroomsAsync(campus.Id, cancellationToken);
            await SeedCollegesAsync(campus.Id, cancellationToken);
            await SeedMajorsAsync(cancellationToken);
            await SeedClassesAsync(cancellationToken);
            await SeedTeachersAsync(cancellationToken);
            await SeedStudentsAsync(cancellationToken);
            await SeedCoursesAsync(cancellationToken);
            await SeedTeacherCourseApplicationsAsync(cancellationToken);
            await LogSummaryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        await cache.RemoveByTagAsync(AppCacheTags.BaseData, cancellationToken);
        await cache.RemoveByTagAsync(AppCacheTags.Timetables, cancellationToken);
        await cache.RemoveByTagAsync(AppCacheTags.Analytics, cancellationToken);
    }

    private async Task EnsureDatabaseIsEmptyAsync(CancellationToken cancellationToken)
    {
        var occupiedAreas = new List<string>();
        if (await db.Campuses.AnyAsync(cancellationToken)) occupiedAreas.Add("校区");
        if (await db.Colleges.AnyAsync(cancellationToken)) occupiedAreas.Add("学院");
        if (await db.Majors.AnyAsync(cancellationToken)) occupiedAreas.Add("专业");
        if (await db.AdministrativeClasses.AnyAsync(cancellationToken)) occupiedAreas.Add("行政班");
        if (await db.Teachers.AnyAsync(cancellationToken)) occupiedAreas.Add("教师");
        if (await db.Students.AnyAsync(cancellationToken)) occupiedAreas.Add("学生");
        if (await db.Courses.AnyAsync(cancellationToken)) occupiedAreas.Add("课程");
        if (await db.AcademicTerms.AnyAsync(cancellationToken)) occupiedAreas.Add("学期");
        if (await db.Buildings.AnyAsync(cancellationToken)) occupiedAreas.Add("教学楼");
        if (await db.Classrooms.AnyAsync(cancellationToken)) occupiedAreas.Add("教室");
        if (await db.TeachingTasks.AnyAsync(cancellationToken)) occupiedAreas.Add("教学任务");

        if (occupiedAreas.Count > 0)
        {
            throw new InvalidOperationException(
                "演示数据只允许写入没有业务数据的新数据库。检测到已有：" +
                string.Join("、", occupiedAreas) +
                "。请创建独立空库，不要清理或覆盖现有生产数据。");
        }
    }

    private async Task LogSummaryAsync(CancellationToken cancellationToken)
    {
        var courseCounts = await db.Courses
            .GroupBy(x => x.Nature)
            .Select(x => new { Nature = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.Nature, x => x.Count, cancellationToken);
        logger.LogInformation(
            "生产演示数据已就绪：学院/教学单位 {CollegeCount}，专业 {MajorCount}，" +
            "行政班 {ClassCount}，教师 {TeacherCount}，学生 {StudentCount}，课程 {CourseCount}；" +
            "公共必修 {GeneralRequiredCount}，公共选修 {GeneralElectiveCount}，" +
            "专业必修 {MajorRequiredCount}，专业选修 {MajorElectiveCount}，实践课程 {PracticeCount}；" +
            "已审核授课资格 {ApplicationCount}。",
            await db.Colleges.CountAsync(cancellationToken),
            await db.Majors.CountAsync(cancellationToken),
            await db.AdministrativeClasses.CountAsync(cancellationToken),
            await db.Teachers.CountAsync(cancellationToken),
            await db.Students.CountAsync(cancellationToken),
            await db.Courses.CountAsync(cancellationToken),
            courseCounts.GetValueOrDefault(CourseNature.GeneralRequired),
            courseCounts.GetValueOrDefault(CourseNature.GeneralElective),
            courseCounts.GetValueOrDefault(CourseNature.MajorRequired),
            courseCounts.GetValueOrDefault(CourseNature.MajorElective),
            courseCounts.GetValueOrDefault(CourseNature.Practice),
            await db.TeacherCourseApplications
                .CountAsync(x => x.Status == TeacherCourseApplicationStatus.Approved,
                    cancellationToken));
    }

    private static string CreateAvailableCode(string preferredCode, ISet<string> existingCodes)
    {
        var candidate = preferredCode;
        var suffix = 1;
        while (!existingCodes.Add(candidate))
        {
            candidate = $"{preferredCode}-{suffix++}";
        }
        return candidate;
    }
}
