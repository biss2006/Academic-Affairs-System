using ClosedXML.Excel;
using System.Text.Json;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class CoursesControllerTests
{
    [Fact]
    public async Task Course_import_rejects_mixed_scope_and_supports_preview_then_commit()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var own = new College { Code = "OWN", Name = "本院" };
        db.AddRange(own, new College { Code = "OTHER", Name = "外院" },
            new CourseCategory { Code = "CORE", Name = "核心课程", IsEnabled = true });
        await db.SaveChangesAsync();
        var excel = new CoursesExcelController(db, new TestDataScope(own.Id), NoOpAppCache.Instance);
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new("en-US");
            var template = Assert.IsType<FileContentResult>(excel.DownloadTemplate());
            using var input = new MemoryStream(template.FileContents);
            using var book = new XLWorkbook(input);
            var sheet = book.Worksheet("Course catalog import");
            Assert.NotEmpty(sheet.DataValidations);
            string[] fields = ["001", "Algorithms", "", "OWN", "CORE", "Major requirement",
                "2", "32", "24", "8", "Examination", "Percentage", "", "Yes", "0"];
            for (var row = 2; row <= 3; row++)
                for (var i = 0; i < fields.Length; i++) sheet.Cell(row, i + 1).Value = fields[i];
            sheet.Cell("A3").Value = "002";
            sheet.Cell("D3").Value = "OTHER";
            System.Globalization.CultureInfo.CurrentUICulture = new("zh-CN");

            async Task<ActionResult?> Import(MemoryStream stream, bool preview)
            {
                stream.Position = 0;
                var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "file", "courses.xlsx");
                return (await excel.Import(file, default, preview)).Result;
            }

            using var mixed = new MemoryStream();
            book.SaveAs(mixed);
            var failure = Assert.IsAssignableFrom<ObjectResult>(await Import(mixed, false));
            Assert.IsAssignableFrom<ValidationProblemDetails>(failure.Value);
            await db.SaveChangesAsync();
            Assert.Empty(await db.Courses.ToListAsync());
            sheet.Row(3).Clear();
            using var valid = new MemoryStream();
            book.SaveAs(valid);
            Assert.IsType<OkObjectResult>(await Import(valid, true));
            Assert.Empty(await db.Courses.ToListAsync());
            Assert.IsType<OkObjectResult>(await Import(valid, false));
            Assert.Equal("001", (await db.Courses.SingleAsync()).Code);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task CollegeAdmin_GetWithoutCollegeFilter_ReturnsOnlyOwnCollegeCourses()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var ownCollege = new College { Code = "OWN", Name = "本院" };
        var otherCollege = new College { Code = "OTHER", Name = "外院" };
        var category = new CourseCategory { Code = "CORE", Name = "核心课程" };
        db.AddRange(
            ownCollege,
            otherCollege,
            category,
            new Course
            {
                Code = "OWN-001", Name = "本院课程", CollegeId = ownCollege.Id,
                CourseCategoryId = category.Id, Nature = CourseNature.MajorRequired,
                Credits = 2, TotalHours = 32, IsEnabled = true
            },
            new Course
            {
                Code = "OTHER-001", Name = "外院通识课程", CollegeId = otherCollege.Id,
                CourseCategoryId = category.Id, Nature = CourseNature.GeneralRequired,
                Credits = 2, TotalHours = 32, IsEnabled = true
            });
        await db.SaveChangesAsync();

        var scope = new TestDataScope(ownCollege.Id);
        var controller = new CoursesController(db, scope, NoOpAppCache.Instance);

        var result = await controller.Get(cancellationToken: CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var page = Assert.IsType<CursorPagedResult<object>>(ok.Value);
        Assert.Equal(1, page.Total);
        Assert.False(page.HasMore);
        var items = JsonSerializer.Serialize(page.Items);
        Assert.Contains("OWN-001", items);
        Assert.DoesNotContain("OTHER-001", items);
    }

    [Fact]
    public async Task CollegeAdmin_CurriculumCourseOptions_IncludeEnabledCoursesFromOtherColleges()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var ownCollege = new College { Code = "OWN", Name = "本院" };
        var otherCollege = new College { Code = "OTHER", Name = "外院" };
        var category = new CourseCategory { Code = "CORE", Name = "核心课程" };
        db.AddRange(
            ownCollege,
            otherCollege,
            category,
            new Course
            {
                Code = "OWN-001", Name = "本院课程", CollegeId = ownCollege.Id,
                CourseCategoryId = category.Id, Nature = CourseNature.MajorRequired,
                Credits = 2, TotalHours = 32, IsEnabled = true
            },
            new Course
            {
                Code = "OTHER-001", Name = "外院课程", CollegeId = otherCollege.Id,
                CourseCategoryId = category.Id, Nature = CourseNature.MajorRequired,
                Credits = 2, TotalHours = 32, IsEnabled = true
            });
        await db.SaveChangesAsync();

        var controller = new CurriculumPlansController(db, new TestDataScope(ownCollege.Id));

        var result = await controller.GetCourseOptions(CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var courses = JsonSerializer.Serialize(ok.Value);
        Assert.Contains("OWN-001", courses);
        Assert.Contains("OTHER-001", courses);
    }

    [Theory]
    [InlineData(CourseEnrollmentStatus.Enrolled, true, 1)]
    [InlineData(CourseEnrollmentStatus.Withdrawn, true, 0)]
    [InlineData(CourseEnrollmentStatus.Waitlisted, true, 0)]
    [InlineData(CourseEnrollmentStatus.Cancelled, true, 0)]
    [InlineData(CourseEnrollmentStatus.Expired, true, 0)]
    [InlineData(CourseEnrollmentStatus.Enrolled, false, 0)]
    public async Task Student_ListAndExport_RespectPersonalEnrollment(
        CourseEnrollmentStatus status, bool isOwner, int expectedCount)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var studentUserId = Guid.NewGuid();
        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major
        {
            Code = "CS01", Name = "软件工程", CollegeId = college.Id, DegreeType = "本科"
        };
        var administrativeClass = new AdministrativeClass
        {
            Code = "SE2601", Name = "软件 2601", MajorId = major.Id, Grade = 2026
        };
        var student = new Student
        {
            StudentNumber = "20260001", Name = "测试学生", UserId = studentUserId,
            AdministrativeClassId = administrativeClass.Id,
            EnrollmentDate = new DateOnly(2026, 9, 1)
        };
        var category = new CourseCategory { Code = "CORE", Name = "核心课程" };
        var selectedCourse = new Course
        {
            Code = "CS102", Name = "数据结构", CollegeId = college.Id,
            CourseCategoryId = category.Id, Nature = CourseNature.MajorElective,
            Credits = 3, TotalHours = 48, IsEnabled = true
        };
        var term = new AcademicTerm
        {
            Code = "2026-1", Name = "2026-2027-1", AcademicYear = "2026-2027",
            Season = TermSeason.Autumn, StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 31), IsCurrent = true
        };
        var task = new TeachingTask
        {
            TaskNumber = "T-CS102", Name = "数据结构选课班", AcademicTermId = term.Id,
            CourseId = selectedCourse.Id, Capacity = 50, Status = TeachingTaskStatus.Published
        };
        var round = new CourseSelectionRound
        {
            AcademicTermId = term.Id, Name = "第一轮", StartsAt = DateTime.UtcNow,
            EndsAt = DateTime.UtcNow.AddDays(1), WithdrawalEndsAt = DateTime.UtcNow.AddDays(2)
        };
        var offering = new CourseSelectionOffering
        {
            CourseSelectionRoundId = round.Id, TeachingTaskId = task.Id, Capacity = 50
        };
        db.AddRange(college, major, administrativeClass, student, category, selectedCourse,
            new ApplicationUser
            {
                Id = studentUserId, UserName = "20260001", DisplayName = "测试学生"
            },
            term, task, round, offering,
            new CourseEnrollment
            {
                CourseSelectionOfferingId = offering.Id, StudentId = student.Id,
                Status = status
            });
        await db.SaveChangesAsync();

        var scope = new StudentDataScope(isOwner ? studentUserId : Guid.NewGuid());
        var controller = new CoursesController(db, scope, NoOpAppCache.Instance);

        var result = await controller.Get(cancellationToken: CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var page = Assert.IsType<CursorPagedResult<object>>(ok.Value);
        Assert.Equal(expectedCount, page.Total);
        Assert.False(page.HasMore);
        var listedCodes = page.Items.Select(item =>
            JsonSerializer.SerializeToElement(item).GetProperty("Code").GetString()).ToArray();
        Assert.Equal(expectedCount == 1 ? new[] { "CS102" } : [], listedCodes);

        var exportController = new CoursesExcelController(db, scope, NoOpAppCache.Instance);
        var export = Assert.IsType<FileContentResult>(await exportController.Export(
            cancellationToken: CancellationToken.None));
        using var workbook = new XLWorkbook(new MemoryStream(export.FileContents));
        var sheet = workbook.Worksheets.First();
        var exportedCodes = sheet.RowsUsed().Skip(1)
            .Select(row => row.Cell(1).GetString()).ToArray();
        Assert.Equal(listedCodes, exportedCodes);
    }

    private sealed class TestDataScope(Guid collegeId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(),
            "学院管理员",
            collegeId,
            DataScope.College,
            new HashSet<string>([SystemRoles.CollegeAdmin]));
    }

    private sealed class StudentDataScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId,
            "测试学生",
            null,
            DataScope.Self,
            new HashSet<string>([SystemRoles.Student]));
    }
}
