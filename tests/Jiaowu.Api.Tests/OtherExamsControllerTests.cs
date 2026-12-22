using System.Globalization;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class OtherExamsControllerTests
{
    [Fact]
    public async Task Batches_AreFilteredAndReturnedByCursorPage()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.OtherExamBatches.AddRange(Enumerable.Range(1, 11).Select(number =>
            new OtherExamBatch
            {
                ExamCode = $"CET-{number:00}",
                Name = $"英语等级考试 {number}",
                ExamDate = new DateOnly(2026, 6, number),
                MetricKind = OtherExamMetricKind.Score,
                MaxScore = 100,
                Status = number == 11
                    ? OtherExamBatchStatus.Published
                    : OtherExamBatchStatus.Draft
            }));
        await db.SaveChangesAsync();

        var controller = new OtherExamsController(db, new TestDataScope(Guid.NewGuid()));
        var result = Assert.IsType<OkObjectResult>(await controller.GetBatches(
            keyword: "英语", status: OtherExamBatchStatus.Draft,
            pageSize: 10, ct: CancellationToken.None));
        var page = Assert.IsType<CursorPagedResult<object>>(result.Value);
        Assert.Equal(10, page.Total);
        Assert.Equal(10, page.Items.Count);
        Assert.False(page.HasMore);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task ReplaceResults_ReplacesExistingResultsInsideTransaction()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major { Code = "SE", Name = "软件工程", CollegeId = college.Id, DegreeType = "工学" };
        var administrativeClass = new AdministrativeClass { Code = "SE202601", Name = "软件工程 2026 级 1 班", MajorId = major.Id, Grade = 2026 };
        var student = new Student
        {
            StudentNumber = "202600001",
            Name = "测试学生",
            AdministrativeClassId = administrativeClass.Id,
            EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1),
            Status = StudentStatus.Active
        };
        var anotherStudent = new Student
        {
            StudentNumber = "202600002",
            Name = "另一测试学生",
            AdministrativeClassId = administrativeClass.Id,
            EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1),
            Status = StudentStatus.Active
        };
        var batch = new OtherExamBatch
        {
            ExamCode = "CET4",
            Name = "大学英语四级",
            ExamDate = new DateOnly(2026, 6, 1),
            MetricKind = OtherExamMetricKind.Score,
            MaxScore = 710,
            Status = OtherExamBatchStatus.Published
        };
        var oldResult = new OtherExamResult
        {
            OtherExamBatchId = batch.Id,
            StudentId = student.Id,
            Score = 500,
            AttemptNumber = 1
        };
        var anotherOldResult = new OtherExamResult
        {
            OtherExamBatchId = batch.Id,
            StudentId = anotherStudent.Id,
            Score = 520,
            AttemptNumber = 1
        };
        db.AddRange(college, major, administrativeClass, student, anotherStudent, batch, oldResult, anotherOldResult);
        await db.SaveChangesAsync();

        var exams = new OtherExamsController(db, new TestDataScope(college.Id));
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_result BEFORE UPDATE ON OtherExamResults
            WHEN EXISTS (SELECT 1 FROM OtherExamResults WHERE Notes = 'changed') BEGIN SELECT RAISE(ABORT, 'test'); END;
            """);
        Assert.IsType<ConflictObjectResult>(await exams.ReplaceResults(batch.Id, new([
            new(student.StudentNumber, 600, null, null, "changed"),
            new(anotherStudent.StudentNumber, 601, null, null, "changed")
        ]), default));
        await db.SaveChangesAsync();
        Assert.Equal(500, (await db.OtherExamResults.AsNoTracking().SingleAsync(x => x.StudentId == student.Id)).Score);
        Assert.Equal(520, (await db.OtherExamResults.AsNoTracking().SingleAsync(x => x.StudentId == anotherStudent.Id)).Score);

        var walletController = new CampusRegistrationsController(db, new TestDataScope(college.Id));
        Assert.Equal("当前余额", Assert.IsType<string[]>(Assert.IsType<OkObjectResult>(walletController.WalletExportHeadersColumns()).Value)[5]);
        var walletExport = Assert.IsType<FileContentResult>(await walletController.ExportWallets(
            student.StudentNumber, null, null, null, null, CancellationToken.None, "1,0", "txt"));
        var walletText = System.Text.Encoding.UTF8.GetString(walletExport.FileContents).TrimStart('\uFEFF');
        Assert.StartsWith("\"姓名\"\t\"学号\"\r\n", walletText);
        Assert.Contains(student.StudentNumber, walletText);
        Assert.DoesNotContain(anotherStudent.StudentNumber, walletText);

        var controller = new OtherExamsController(db, new TestDataScope(college.Id));
        var headers = Assert.IsType<string[]>(Assert.IsType<OkObjectResult>(controller.ExportColumns()).Value);
        Assert.Equal("学号", headers[0]);
        var export = Assert.IsType<FileContentResult>(await controller.ExportResults(
            batch.Id, keyword: student.StudentNumber, ct: CancellationToken.None, columns: "1,0", format: "txt"));
        var text = System.Text.Encoding.UTF8.GetString(export.FileContents).TrimStart('\uFEFF');
        Assert.StartsWith("\"姓名\"\t\"学号\"\r\n", text);
        Assert.Contains(student.StudentNumber, text);
        Assert.DoesNotContain(anotherStudent.StudentNumber, text);
        var result = await controller.ReplaceResults(batch.Id, new ReplaceOtherExamResultsRequest([
            new OtherExamResultRequest(student.StudentNumber, 610.5m, null, null, "已复核")
        ]), CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        db.ChangeTracker.Clear();
        var saved = await db.OtherExamResults.SingleAsync(x => x.StudentId == student.Id);
        Assert.Equal(610.5m, saved.Score);
        Assert.Equal("已复核", saved.Notes);
        Assert.Equal(1, saved.AttemptNumber);
        Assert.Equal(2, await db.OtherExamResults.CountAsync(x => x.OtherExamBatchId == batch.Id));
        Assert.Equal(520m, (await db.OtherExamResults.SingleAsync(x => x.StudentId == anotherStudent.Id)).Score);
        Assert.Equal(OtherExamBatchStatus.Published, (await db.OtherExamBatches.SingleAsync()).Status);
    }

    [Fact]
    public async Task ReplaceResults_RejectsOverlongNotesBeforeDatabaseSave()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major { Code = "SE", Name = "软件工程", CollegeId = college.Id, DegreeType = "工学" };
        var administrativeClass = new AdministrativeClass { Code = "SE202601", Name = "软件工程 2026 级 1 班", MajorId = major.Id, Grade = 2026 };
        var student = new Student { StudentNumber = "202600001", Name = "测试学生", AdministrativeClassId = administrativeClass.Id, EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1), Status = StudentStatus.Active };
        var batch = new OtherExamBatch { ExamCode = "CET4", Name = "大学英语四级", ExamDate = new DateOnly(2026, 6, 1), MetricKind = OtherExamMetricKind.Score, MaxScore = 710 };
        db.AddRange(college, major, administrativeClass, student, batch);
        await db.SaveChangesAsync();

        var controller = new OtherExamsController(db, new TestDataScope(college.Id));
        var result = await controller.ReplaceResults(batch.Id, new ReplaceOtherExamResultsRequest([
            new OtherExamResultRequest(student.StudentNumber, 610, null, null, new string('注', 501))
        ]), CancellationToken.None);

        var validation = Assert.IsType<ObjectResult>(result);
        Assert.Contains("备注不能超过 500 个字符", Assert.IsType<ValidationProblemDetails>(validation.Value).Detail);
        Assert.Empty(await db.OtherExamResults.ToListAsync());
    }

    [Theory]
    [InlineData("en-US", "zh-CN", "Pass or fail", "Pass")]
    [InlineData("zh-CN", "en-US", "是否合格", "合格")]
    public async Task Import_AcceptsOtherCultureTemplateAndPublishesOnce(
        string templateCulture, string uploadCulture, string header, string value)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major { Code = "SE", Name = "软件工程", CollegeId = college.Id, DegreeType = "工学" };
        var administrativeClass = new AdministrativeClass { Code = "SE202601", Name = "软件工程 2026 级 1 班", MajorId = major.Id, Grade = 2026 };
        var student = new Student { StudentNumber = "202600001", Name = "测试学生", AdministrativeClassId = administrativeClass.Id, EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1), Status = StudentStatus.Active };
        var batch = new OtherExamBatch { ExamCode = "CET4", Name = "大学英语四级", ExamDate = new DateOnly(2026, 6, 1), MetricKind = OtherExamMetricKind.PassFail };
        db.AddRange(college, major, administrativeClass, student, batch);
        await db.SaveChangesAsync();

        var controller = new OtherExamsController(db, new TestDataScope(college.Id));
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(templateCulture);
            var download = Assert.IsType<FileContentResult>(await controller.DownloadTemplate(batch.Id, default));
            using var source = new MemoryStream(download.FileContents);
            using var book = new XLWorkbook(source);
            var sheet = book.Worksheet(templateCulture == "zh-CN" ? "其他考试成绩导入" : "Other exam results");
            Assert.Equal(header, sheet.Cell(1, 2).GetString());
            sheet.Cell(2, 1).Value = student.StudentNumber;
            sheet.Cell(2, 2).Value = value;
            using var data = new MemoryStream();
            book.SaveAs(data);
            data.Position = 0;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(uploadCulture);
            var file = new FormFile(data, 0, data.Length, "file", "results.xlsx");
            Assert.IsType<OkObjectResult>(await controller.Import(batch.Id, file, default));
            Assert.True((await db.OtherExamResults.AsNoTracking().SingleAsync()).IsPassed);
            Assert.IsType<OkObjectResult>(await controller.Publish(batch.Id, default));
            Assert.Equal(1, (await db.OtherExamBatches.AsNoTracking().SingleAsync()).PublicationCount);
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    private sealed class TestDataScope(Guid collegeId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(),
            "测试管理员",
            collegeId,
            DataScope.College,
            new HashSet<string>([SystemRoles.CollegeAdmin]));
    }
}
