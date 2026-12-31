using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class CourseGroupCurriculumImportTests
{
    [Fact]
    public async Task Import_uses_each_course_group_members_recommended_semester()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major
        {
            Code = "CS01", Name = "软件工程", CollegeId = college.Id,
            DegreeType = "工学学士", SchoolingYears = 4
        };
        var category = new CourseCategory { Code = "CORE", Name = "专业核心" };
        var firstCourse = new Course
        {
            Code = "CS101", Name = "程序设计", CollegeId = college.Id,
            CourseCategoryId = category.Id, Credits = 3, TotalHours = 48,
            Nature = CourseNature.MajorRequired, IsEnabled = true
        };
        var laterCourse = new Course
        {
            Code = "CS301", Name = "软件工程", CollegeId = college.Id,
            CourseCategoryId = category.Id, Credits = 3, TotalHours = 48,
            Nature = CourseNature.MajorRequired, IsEnabled = true
        };
        var plan = new CurriculumPlan
        {
            MajorId = major.Id, Name = "软件工程培养方案", Version = "2026版",
            EffectiveGrade = 2026, TotalCredits = 160,
            Modules = [new CurriculumModule { Code = "CORE", Name = "专业核心", RequiredCredits = 6 }]
        };
        var group = new CourseGroup
        {
            Code = "CS-CORE", Name = "专业核心课程组",
            Courses =
            [
                new CourseGroupCourse { CourseId = firstCourse.Id, RecommendedSemester = 1 },
                new CourseGroupCourse { CourseId = laterCourse.Id, RecommendedSemester = 5 }
            ]
        };
        db.AddRange(college, major, category, firstCourse, laterCourse, plan, group);
        await db.SaveChangesAsync();

        var controller = new CurriculumPlansController(db, new TestDataScope(college.Id));
        var moduleId = plan.Modules.Single().Id;

        var result = await controller.AddCourseGroup(
            plan.Id,
            moduleId,
            group.Id,
            new CurriculumCourseGroupImportRequest(CurriculumCourseType.Required, null),
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        var imported = await db.CurriculumCourses.AsNoTracking()
            .OrderBy(x => x.RecommendedSemester)
            .Select(x => new { x.CourseId, x.RecommendedSemester, x.Type })
            .ToListAsync();
        Assert.Collection(imported,
            item =>
            {
                Assert.Equal(firstCourse.Id, item.CourseId);
                Assert.Equal(1, item.RecommendedSemester);
                Assert.Equal(CurriculumCourseType.Required, item.Type);
            },
            item =>
            {
                Assert.Equal(laterCourse.Id, item.CourseId);
                Assert.Equal(5, item.RecommendedSemester);
                Assert.Equal(CurriculumCourseType.Required, item.Type);
            });

        var outside = new CurriculumPlansController(db, new TestDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outside.GetPlan(plan.Id, default));
        Assert.IsType<NotFoundResult>(await outside.Publish(plan.Id, default));
        Assert.IsType<ConflictObjectResult>(await controller.Publish(plan.Id, default));
        Assert.IsType<NoContentResult>(await controller.Update(plan.Id,
            new CurriculumPlanRequest(major.Id, plan.Name, plan.Version, plan.EffectiveGrade, 6, null),
            default));
        Assert.IsType<NoContentResult>(await controller.Publish(plan.Id, default));
        Assert.IsType<ConflictObjectResult>(await controller.Publish(plan.Id, default));
    }

    private sealed class TestDataScope(Guid collegeId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(), "学院管理员", collegeId, DataScope.College,
            new HashSet<string>([SystemRoles.CollegeAdmin]));
    }
}
