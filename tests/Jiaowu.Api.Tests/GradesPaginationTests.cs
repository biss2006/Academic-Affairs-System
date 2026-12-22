using Jiaowu.Api.Modules.Approvals.Contracts;
using System.Globalization;
using Jiaowu.Api.Modules.Grades.Contracts;
using ClosedXML.Excel;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Jiaowu.Api.Tests;

public sealed class GradesPaginationTests
{
    private static async Task AssertNotificationRollbackAsync(AppDbContext db, Func<Task<ActionResult>> command)
    {
        var count = await db.Notifications.CountAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_grade_notice BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'grade notice rejected'); END;
            """);
        var error = await Assert.ThrowsAsync<DbUpdateException>(command);
        Assert.Contains("grade notice rejected", error.InnerException?.Message);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_grade_notice");
        Assert.Empty(db.ChangeTracker.Entries());
        await db.SaveChangesAsync();
        Assert.Equal(count, await db.Notifications.CountAsync());
    }

    [Theory]
    [InlineData("zh-CN", "成绩记录已发生变化，请刷新后重试。")]
    [InlineData("en-US", "The grade record has changed. Refresh and try again.")]
    public async Task ReviewConflict_DiscardsPendingDecisionAndAllowsRetry(string culture, string detail)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (_, sheet) = await SeedGradeSheetsAsync(db);
        sheet.Status = GradeSheetStatus.Submitted;
        await db.SaveChangesAsync();
        var controller = new GradesController(db, new AllScope());
        static void RejectSave(object? sender, SavingChangesEventArgs args) => throw new DbUpdateConcurrencyException();
        var original = CultureInfo.CurrentUICulture;
        db.SavingChanges += RejectSave;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var response = Assert.IsType<ConflictObjectResult>(await controller.Approve(sheet.Id, default));
            Assert.Equal(detail, Assert.IsType<ProblemDetails>(response.Value).Detail);
        }
        finally
        {
            db.SavingChanges -= RejectSave;
            CultureInfo.CurrentUICulture = original;
        }

        Assert.Empty(db.ChangeTracker.Entries());
        await db.SaveChangesAsync();
        Assert.Equal(GradeSheetStatus.Submitted, await db.GradeSheets.Select(x => x.Status).SingleAsync());
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.IsType<NoContentResult>(await controller.Approve(sheet.Id, default));
        Assert.Single(await db.ApprovalReviewEvents.ToListAsync());
    }

    [Fact]
    public async Task IncompleteSubmission_PreservesStoredTotalsAndReturnsMissingEntryCode()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (_, sheet) = await SeedGradeSheetsAsync(db);
        var records = sheet.Records.Take(2).ToArray();
        records[0].RegularScore = 90;
        records[0].FinalScore = 80;
        records[0].ItemScores.Add(new GradeItemScore { GradeItemId = sheet.Items.Single().Id, Score = 75 });
        records[1].TotalScore = 50;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new GradesController(db, new AllScope());
        Assert.IsType<ConflictObjectResult>(await controller.SubmitRecords(
            sheet.Id, new GradeRecordBatchRequest([records[0].Id, records[1].Id]), default));
        Assert.False(db.ChangeTracker.HasChanges());
        var failure = Assert.IsType<ConflictObjectResult>(await controller.Submit(sheet.Id, default));
        Assert.Equal("grades.required_entries_missing", Assert.IsType<ProblemDetails>(failure.Value).Extensions["code"]);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Empty(await db.GradeSubmissionBatches.ToListAsync());
        Assert.Empty(await db.GradeScoreSubmissions.ToListAsync());
    }

    [Fact]
    public async Task EvaluationTool_UsesThresholdsAndPreservesSubmittedEvaluations()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (_, sheet) = await SeedGradeSheetsAsync(db);
        sheet.EvaluationMethod = GradeEvaluationMethod.LetterGrade;
        var records = sheet.Records.Take(2).ToArray();
        foreach (var record in records)
        {
            record.RegularScore = 85;
            record.FinalScore = 85;
            record.ItemScores.Add(new GradeItemScore { GradeItemId = sheet.Items.Single().Id, Score = 85 });
        }
        records[1].Result = GradeResult.C;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new GradesController(db, new AllScope());
        Assert.IsType<OkObjectResult>(await controller.PartialSubmit(sheet.Id,
            new GradePartialSubmitRequest([records[1].Id], false, false, null, true), default));
        var invalid = Assert.IsAssignableFrom<ObjectResult>(await controller.ApplyEvaluationTool(
            sheet.Id, new GradeEvaluationToolRequest(AMinimum: 80, BMinimum: 80), default));
        Assert.IsType<ValidationProblemDetails>(invalid.Value);
        Assert.IsType<OkObjectResult>(await controller.ApplyEvaluationTool(
            sheet.Id, new GradeEvaluationToolRequest(AMinimum: 85), default));
        db.ChangeTracker.Clear();
        var graded = await db.GradeRecords.SingleAsync(x => x.Id == records[0].Id);
        Assert.Equal(GradeResult.A, graded.Result);
        Assert.Equal(4m, graded.GradePoint);
        Assert.Equal(GradeResult.C, (await db.GradeRecords.SingleAsync(x => x.Id == records[1].Id)).Result);
    }

    [Fact]
    public async Task BatchReturn_UnlocksOnlyItsScoresAndNotifiesAssignedTeacherInBothLanguages()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (_, sheet) = await SeedGradeSheetsAsync(db);
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "teacher", DisplayName = "教师" };
        var teacher = new Teacher
        {
            Name = user.DisplayName, TeacherNumber = "T01", UserId = user.Id,
            CollegeId = await db.Colleges.Select(x => x.Id).SingleAsync()
        };
        var batch = new GradeSubmissionBatch { GradeSheetId = sheet.Id, SubmittedByUserId = user.Id };
        var record = sheet.Records.First();
        db.AddRange(user, teacher, new TeachingTaskTeacher { TeacherId = teacher.Id, TeachingTaskId = sheet.TeachingTaskId },
            batch, new GradeScoreSubmission
            {
                GradeRecordId = record.Id, ComponentType = GradeScoreComponentType.RegularScore,
                GradeSubmissionBatchId = batch.Id, SubmittedByUserId = user.Id
            },
            new GradeScoreSubmission
            {
                GradeRecordId = record.Id, ComponentType = GradeScoreComponentType.FinalScore, SubmittedByUserId = user.Id
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var scope = new CurrentUserScope(user.Id, null, null, DataScope.Self, new HashSet<string> { SystemRoles.Teacher });
        var assigned = new GradesController(db, new FixedScope(scope));
        var unrelated = new GradesController(db, new FixedScope(scope with { UserId = Guid.NewGuid() }));
        Assert.IsType<OkObjectResult>(await assigned.GetCourseStatistics(sheet.Id, default));
        Assert.IsType<ForbidResult>(await unrelated.GetCourseStatistics(sheet.Id, default));
        Assert.IsType<ForbidResult>(await assigned.ReturnSubmissionBatch(batch.Id, new("请核对"), default));
        var reviewer = new GradesController(db, new AllScope());
        await AssertNotificationRollbackAsync(db, () => reviewer.ReturnSubmissionBatch(batch.Id, new("请核对"), default));
        Assert.Equal(GradeSheetStatus.Submitted, await db.GradeSubmissionBatches.Select(x => x.Status).SingleAsync());
        Assert.Equal(2, await db.GradeScoreSubmissions.CountAsync());
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.IsType<NoContentResult>(await reviewer.ReturnSubmissionBatch(batch.Id, new(" 请核对 "), default));
        Assert.IsType<ConflictObjectResult>(await reviewer.ApproveSubmissionBatch(batch.Id, default));
        db.ChangeTracker.Clear();
        Assert.Equal(GradeScoreComponentType.FinalScore, (await db.GradeScoreSubmissions.SingleAsync()).ComponentType);
        Assert.Equal("请核对", (await db.ApprovalReviewEvents.SingleAsync()).Comment);
        var notice = await db.Notifications.Include(x => x.Translations).SingleAsync(x => x.UserId == user.Id);
        Assert.Equal("部分成绩被退回", notice.Title);
        var english = Assert.Single(notice.Translations, x => x.Culture == "en-US");
        Assert.Equal("Partial grades returned", english.Title);
        Assert.Contains("请核对", english.Content);
    }

    private sealed class GradeUpload(Stream source, Func<Task> onCopy)
        : FormFile(source, 0, source.Length, "file", "grades.xlsx"), IFormFile
    {
        public int Copies { get; private set; }

        async Task IFormFile.CopyToAsync(Stream target, CancellationToken cancellationToken)
        {
            Copies++;
            await onCopy();
            await base.CopyToAsync(target, cancellationToken);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Import_ParsesOnceAndRechecksStructureOnWrite(bool changeWeights)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var failure = new CommitFailureInterceptor(afterCommit: false);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection).AddInterceptors(failure)
            .ReplaceService<IExecutionStrategyFactory, CommitRetryStrategyFactory>().Options);
        await db.Database.EnsureCreatedAsync();
        var (_, sheet) = await SeedGradeSheetsAsync(db);
        var controller = new GradesController(db, new AllScope());
        var template = Assert.IsType<FileContentResult>(await controller.DownloadTemplate(sheet.Id, default));
        using var input = new MemoryStream(template.FileContents);
        using var workbook = new XLWorkbook(input);
        workbook.Worksheet("成绩导入").Cell("D2").Value = 88;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        var upload = new GradeUpload(stream, async () =>
        {
            Assert.Null(db.Database.CurrentTransaction);
            if (changeWeights)
                await db.GradeSheets.Where(x => x.Id == sheet.Id).ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.RegularWeight, 30m).SetProperty(x => x.FinalWeight, 50m));
        });

        failure.Armed = !changeWeights;
        var result = await controller.ImportGrades(sheet.Id, upload, default);
        Assert.Equal(1, upload.Copies);
        if (changeWeights)
        {
            Assert.IsType<ConflictObjectResult>(result);
            Assert.Empty(db.ChangeTracker.Entries());
            Assert.False(await db.GradeRecords.AnyAsync(x => x.RegularScore != null));
        }
        else
        {
            Assert.IsType<OkObjectResult>(result);
            Assert.Equal(1, failure.Failures);
            Assert.Equal(1, await db.GradeRecords.CountAsync(x => x.RegularScore == 88m));
        }
    }

    [Fact]
    public async Task GradeTemplate_RoundTripsAcrossLanguages()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (_, sheet) = await SeedGradeSheetsAsync(db);
        sheet.EvaluationMethod = GradeEvaluationMethod.PassFail;
        await db.SaveChangesAsync();
        var controller = new GradesController(db, new AllScope());
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            var chinese = Assert.IsType<FileContentResult>(await controller.DownloadTemplate(sheet.Id, default));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            using var source = new MemoryStream(chinese.FileContents);
            Assert.IsType<OkObjectResult>(await controller.ImportGrades(sheet.Id,
                new FormFile(source, 0, source.Length, "file", "grades.xlsx"), default));
            var english = Assert.IsType<FileContentResult>(await controller.DownloadTemplate(sheet.Id, default));
            Assert.Contains("Import template", english.FileDownloadName);
            using var stream = new MemoryStream(english.FileContents);
            using var workbook = new XLWorkbook(stream);
            var page = workbook.Worksheet("Grade import");
            Assert.Equal("Student number", page.Cell("A1").GetString());
            Assert.Equal("Normal", page.Cell("I2").GetString());
            Assert.Contains("Absent", page.Cell("G2").FormulaA1);
            page.Cell("H2").Value = "Pass";
            page.Cell("I2").Value = "Deferred";
            using var upload = new MemoryStream();
            workbook.SaveAs(upload);
            upload.Position = 0;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            Assert.IsType<OkObjectResult>(await controller.ImportGrades(sheet.Id,
                new FormFile(upload, 0, upload.Length, "file", "grades.xlsx"), default));
            db.ChangeTracker.Clear();
            var saved = await db.GradeRecords.SingleAsync(x => x.ExamStatus == GradeExamStatus.Deferred);
            Assert.Equal(GradeResult.Pass, saved.Result);
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public async Task GradeEntry_RejectsInvalidBatchWithoutLeavingTrackedChanges()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (_, sheet) = await SeedGradeSheetsAsync(db);
        var records = sheet.Records.Take(2).ToArray();
        db.ChangeTracker.Clear();
        var controller = new GradesController(db, new AllScope());
        var weights = new GradeWeightsRequest(30, 60, [new GradeItemRequest("Quiz", 10)]);
        var reviewer = new FixedScope(new CurrentUserScope(
            Guid.NewGuid(), null, null, DataScope.All, new HashSet<string> { SystemRoles.AcademicAdmin }));
        Assert.IsType<ForbidResult>(await new GradesController(db, reviewer)
            .UpdateWeights(sheet.Id, weights, default));
        Assert.IsType<NoContentResult>(await controller.UpdateWeights(sheet.Id, weights, default));
        db.ChangeTracker.Clear();
        var item = await db.GradeItems.SingleAsync(x => x.GradeSheetId == sheet.Id);
        Assert.Equal("Quiz", item.Name);

        var first = new GradeRecordRequest(records[0].Id, 80, 90,
            [new GradeItemScoreRequest(item.Id, 70)], GradeExamStatus.Normal, "draft");
        var invalid = first with { Id = records[1].Id, FinalScore = 101 };
        var rejected = await controller.UpdateRecords(sheet.Id, new GradeRecordsRequest([first, invalid]), default);
        var problem = Assert.IsType<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(rejected).Value);
        Assert.Equal(Infrastructure.Localization.SharedResourceText.Get("Grades.Errors.GradesMustBeBetween0And100"), problem.Detail);
        Assert.False(db.ChangeTracker.HasChanges());

        Assert.IsType<NoContentResult>(await controller.UpdateRecords(
            sheet.Id, new GradeRecordsRequest([first]), default));
        db.ChangeTracker.Clear();
        var saved = await db.GradeRecords.Include(x => x.ItemScores).SingleAsync(x => x.Id == first.Id);
        Assert.Equal(85m, saved.TotalScore);
        Assert.Equal(70m, Assert.Single(saved.ItemScores).Score);
        Assert.Null((await db.GradeRecords.SingleAsync(x => x.Id == invalid.Id)).RegularScore);
        db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_weight_change BEFORE UPDATE ON GradeSheets
            BEGIN SELECT RAISE(ABORT, 'weight update failed'); END;
            """);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => controller.UpdateWeights(
            sheet.Id, new GradeWeightsRequest(40, 60, []), default));
        Assert.Contains("weight update failed", failure.InnerException?.Message);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_weight_change");
        Assert.Empty(db.ChangeTracker.Entries());
        await db.SaveChangesAsync();
        Assert.Equal(weights.RegularWeight, await db.GradeSheets.Select(x => x.RegularWeight).SingleAsync());
        Assert.Equal(70m, await db.GradeItemScores
            .Where(x => x.GradeItemId == item.Id && x.GradeRecordId == first.Id)
            .Select(x => x.Score).SingleAsync());

        Assert.IsType<NoContentResult>(await controller.UpdateWeights(
            sheet.Id, new GradeWeightsRequest(40, 60, []), default));
        db.ChangeTracker.Clear();
        Assert.False(await db.GradeItemScores.AnyAsync(x => x.GradeItemId == item.Id));
        Assert.Equal(86m, (await db.GradeRecords.SingleAsync(x => x.Id == first.Id)).TotalScore);
    }

    [Fact]
    public async Task GradeTasksAndStudentRecords_AreReturnedByPage()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options);
        await db.Database.EnsureCreatedAsync();

        var (term, sheet) = await SeedGradeSheetsAsync(db);
        var controller = new GradesController(db, new AllScope());
        var listResult = await controller.GetSheets(
            term.Id,
            null,
            null,
            1,
            10,
            CancellationToken.None);
        var listOk = Assert.IsType<OkObjectResult>(listResult);
        var page = Assert.IsType<PagedResult<object>>(listOk.Value);
        Assert.Equal(11, page.Total);
        Assert.Equal(10, page.Items.Count);

        var firstDetail = Assert.IsType<OkObjectResult>(await controller.GetSheet(
            sheet.Id,
            1,
            10,
            null,
            CancellationToken.None));
        var firstSheet = firstDetail.Value!.GetType().GetProperty("Sheet")!
            .GetValue(firstDetail.Value)!;
        Assert.Equal(11, ReadInt(firstSheet, "RecordTotal"));
        Assert.Equal(10, ReadItems(firstSheet, "Records").Count);

        var secondDetail = Assert.IsType<OkObjectResult>(await controller.GetSheet(
            sheet.Id,
            2,
            10,
            null,
            CancellationToken.None));
        var secondSheet = secondDetail.Value!.GetType().GetProperty("Sheet")!
            .GetValue(secondDetail.Value)!;
        Assert.Single(ReadItems(secondSheet, "Records"));
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin, DataScope.All)]
    [InlineData(SystemRoles.AcademicAdmin, DataScope.All)]
    [InlineData(SystemRoles.CollegeAdmin, DataScope.College)]
    public async Task ExportSheet_IncludesAllRecordsAndRespectsCollegeScope(string role, DataScope scope)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var (_, sheet) = await SeedGradeSheetsAsync(db);
        var collegeId = await db.Colleges.Select(college => college.Id).SingleAsync();
        var lastRecord = sheet.Records.Last();
        lastRecord.ItemScores.Add(new GradeItemScore { GradeItemId = sheet.Items.Single().Id, Score = 90 });
        lastRecord.TotalScore = 85;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var user = new CurrentUserScope(Guid.NewGuid(), "管理员", collegeId, scope, new HashSet<string> { role });
        var controller = new GradesController(db, new FixedScope(user));
        var headers = Assert.IsType<OkObjectResult>(await controller.ExportSheet(
            sheet.Id, CancellationToken.None, columnsOnly: true));
        var columns = Assert.IsType<List<string>>(headers.Value);
        var file = Assert.IsType<FileContentResult>(await controller.ExportSheet(
            sheet.Id, CancellationToken.None, columns: $"{columns.IndexOf("学号")},{columns.IndexOf("总评成绩")},{columns.IndexOf("实验")}"));
        using var workbook = new XLWorkbook(new MemoryStream(file.FileContents));
        var worksheet = workbook.Worksheet("课程成绩");
        Assert.Equal(12, worksheet.LastRowUsed()!.RowNumber());
        Assert.Equal("总评成绩", worksheet.Cell(1, 2).GetString());
        Assert.Equal("202601011", worksheet.Cell(12, 1).GetString());
        Assert.Equal(85, worksheet.Cell(12, 2).GetDouble());
        Assert.Equal(90, worksheet.Cell(12, 3).GetDouble());
        Assert.True(worksheet.Cell(2, 2).IsEmpty());

        if (scope == DataScope.College)
        {
            var otherCollege = new GradesController(db, new FixedScope(user with { CollegeId = Guid.NewGuid() }));
            Assert.IsType<NotFoundResult>(await otherCollege.ExportSheet(sheet.Id, CancellationToken.None));
            Assert.IsType<NotFoundResult>(await otherCollege.ExportSheet(sheet.Id, CancellationToken.None, columnsOnly: true));
        }
    }

    [Theory]
    [InlineData(GradeEvaluationMethod.Percentage, null, null, 4)]
    [InlineData(GradeEvaluationMethod.PassFail, GradeResult.Pass, GradeResult.A, 2)]
    [InlineData(GradeEvaluationMethod.LetterGrade, GradeResult.E, GradeResult.Fail, 2)]
    public async Task MissingRequiredGrades_CanBeFilteredBeforePaging(
        GradeEvaluationMethod method, GradeResult? validResult, GradeResult? invalidResult, int missingCount)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var (_, sheet) = await SeedGradeSheetsAsync(db);
        sheet.EvaluationMethod = method;
        var item = Assert.Single(sheet.Items);
        var optionalItem = new GradeItem { GradeSheetId = sheet.Id, Name = "选填项", Weight = 0, SortOrder = 1 };
        db.GradeItems.Add(optionalItem);
        var records = sheet.Records.OrderBy(record => record.Student!.StudentNumber).ToArray();
        foreach (var record in records)
        {
            record.RegularScore = 0;
            record.FinalScore = 70;
            record.Result = validResult;
            record.ItemScores.Add(new GradeItemScore { GradeItemId = item.Id, Score = 80 });
            record.ItemScores.Add(new GradeItemScore { GradeItem = optionalItem });
        }
        records[0].ExamStatus = GradeExamStatus.Deferred;
        records[0].Result = null;
        records[0].RegularScore = null;
        records[1].RegularScore = null;
        records[1].Result = invalidResult;
        records[3].FinalScore = null;
        records[4].ItemScores.Single(score => score.GradeItemId == item.Id).Score = null;
        records[^1].RegularScore = null;
        records[^1].Result = null;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new GradesController(db, new AllScope());
        var filtered = await ReadSheetAsync(recordPage: 1);
        Assert.Equal(11, ReadInt(filtered, "RosterTotal"));
        Assert.Equal(missingCount, ReadInt(filtered, "RecordTotal"));
        Assert.Contains(ReadItems(filtered, "Records"), record =>
            Equals(records[^1].Id, record.GetType().GetProperty("Id")!.GetValue(record)));

        var narrowed = await ReadSheetAsync(recordPage: 2, keyword: records[^1].Student!.StudentNumber);
        Assert.Equal(1, ReadInt(narrowed, "RecordPage"));
        Assert.Equal(1, ReadInt(narrowed, "RecordTotal"));
        Assert.Single(ReadItems(narrowed, "Records"));

        var conflict = Assert.IsType<ConflictObjectResult>(await controller.Submit(sheet.Id, default));
        var problem = Assert.IsType<ProblemDetails>(conflict.Value);
        Assert.Equal("grades.required_entries_missing", problem.Extensions["code"]);

        async Task<object> ReadSheetAsync(int recordPage, string? keyword = null)
        {
            var result = Assert.IsType<OkObjectResult>(await controller.GetSheet(
                sheet.Id, recordPage, 10, keyword, missingRequiredOnly: true));
            return result.Value!.GetType().GetProperty("Sheet")!.GetValue(result.Value)!;
        }
    }

    [Fact]
    public async Task GradeTemplate_PreservesMakeupAndLabScoresAndRejectsInvalidRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var (_, sheet) = await SeedGradeSheetsAsync(db);
        var record = sheet.Records.First();
        var makeupRecord = sheet.Records.Skip(1).First();
        var item = Assert.Single(sheet.Items);
        item.SourceType = GradeItemSourceType.ExperimentSummary;
        makeupRecord.ExamStatus = GradeExamStatus.Makeup;
        makeupRecord.TotalScore = 60m;
        record.RegularScore = 90m;
        record.FinalScore = 80m;
        record.ItemScores.Add(new GradeItemScore { GradeItemId = item.Id, Score = 85m });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new GradesController(db, new AllScope());
        var templateResult = Assert.IsType<FileContentResult>(
            await controller.DownloadTemplate(sheet.Id, CancellationToken.None));
        using var stream = new MemoryStream(templateResult.FileContents);
        using var workbook = new XLWorkbook(stream);
        var worksheet = workbook.Worksheet("成绩导入");
        Assert.Equal(
            ["学号", "姓名", "班级", "平时成绩", "实验", "期末成绩", "总分（自动计算）", "最终评价", "考试状态", "备注"],
            worksheet.Row(1).CellsUsed().Select(cell => cell.GetString()));
        Assert.Contains("D2*20/100", worksheet.Cell("G2").FormulaA1);
        Assert.Contains("E2*20/100", worksheet.Cell("G2").FormulaA1);
        Assert.Contains("F2*60/100", worksheet.Cell("G2").FormulaA1);
        Assert.Equal("补考", worksheet.Cell("I3").GetString());
        Assert.Equal(60d, worksheet.Cell("G3").GetDouble());
        Assert.Equal(85d, worksheet.Cell("E2").GetDouble());
        Assert.Equal(83d, worksheet.Cell("G2").GetDouble());

        worksheet.Cell("E2").Clear(XLClearOptions.Contents);
        using var validUpload = new MemoryStream();
        Assert.IsType<OkObjectResult>(await ImportAsync(controller, validUpload));
        db.ChangeTracker.Clear();
        var saved = await db.GradeRecords.Include(x => x.ItemScores).SingleAsync(x => x.Id == record.Id);
        Assert.Equal(83m, saved.TotalScore);
        Assert.Equal(85m, Assert.Single(saved.ItemScores).Score);
        var savedMakeup = (await db.GradeRecords.FindAsync(makeupRecord.Id))!;
        Assert.Equal(GradeExamStatus.Makeup, savedMakeup.ExamStatus);
        Assert.Equal(60m, savedMakeup.TotalScore);

        worksheet.Cell("D2").Value = 95;
        worksheet.Cell("E2").Value = 85;
        worksheet.Cell("I3").Value = "正常";
        worksheet.Cell("E4").Value = 99;
        var studentNumber = worksheet.Cell("A2").GetString();
        worksheet.Cell("A5").Value = studentNumber;
        using var invalidUpload = new MemoryStream();
        var response = Assert.IsAssignableFrom<ObjectResult>(
            await ImportAsync(new GradesController(db, new AllScope()), invalidUpload));
        var errors = Assert.IsType<ValidationProblemDetails>(response.Value).Errors["file"];
        Assert.Contains(errors, error => error.Contains("补考") && error.Contains("3"));
        Assert.Contains(errors, error => error.Contains("实验") && error.Contains("4"));
        Assert.Contains(errors, error => error.Contains(studentNumber) && error.Contains("5"));
        Assert.False(db.ChangeTracker.HasChanges());
        db.ChangeTracker.Clear();
        Assert.Equal(90m, (await db.GradeRecords.FindAsync(record.Id))!.RegularScore);

        async Task<ActionResult> ImportAsync(GradesController grades, MemoryStream upload)
        {
            workbook.SaveAs(upload);
            upload.Position = 0;
            return await grades.ImportGrades(
                sheet.Id, new FormFile(upload, 0, upload.Length, "file", "成绩.xlsx"), default);
        }
    }

    private static async Task<(AcademicTerm Term, GradeSheet Sheet)> SeedGradeSheetsAsync(AppDbContext db)
    {
        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major
        {
            Code = "080901",
            Name = "计算机科学与技术",
            CollegeId = college.Id,
            DegreeType = "工学学士"
        };
        var administrativeClass = new AdministrativeClass
        {
            Code = "CS2026-01",
            Name = "计科 2026-1 班",
            MajorId = major.Id,
            Grade = 2026
        };
        var course = new Course
        {
            Code = "CS101",
            Name = "程序设计基础",
            CollegeId = college.Id,
            Credits = 4,
            TotalHours = 64,
            LectureHours = 48,
            PracticeHours = 16,
            Nature = CourseNature.MajorRequired,
            AssessmentMethod = AssessmentMethod.Examination
        };
        var term = new AcademicTerm
        {
            Code = "2026-1",
            Name = "2026—2027 学年第一学期",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 20)
        };
        var tasks = Enumerable.Range(1, 11)
            .Select(number => new TeachingTask
            {
                TaskNumber = $"2026-1-CS101-{number:00}",
                Name = $"程序设计基础教学班 {number}",
                AcademicTermId = term.Id,
                CourseId = course.Id,
                Capacity = 60,
                Status = TeachingTaskStatus.Published
            })
            .ToList();
        var students = Enumerable.Range(1, 11)
            .Select(number => new Student
            {
                StudentNumber = $"202601{number:000}",
                Name = $"学生 {number}",
                AdministrativeClassId = administrativeClass.Id,
                EnrollmentYear = 2026,
                EnrollmentDate = new DateOnly(2026, 9, 1)
            })
            .ToList();
        var sheet = new GradeSheet
        {
            TeachingTaskId = tasks[0].Id,
            RegularWeight = 20,
            FinalWeight = 60,
            Items =
            [
                new GradeItem { Name = "实验", Weight = 20, SortOrder = 0 }
            ],
            Records = students.Select(student => new GradeRecord
            {
                StudentId = student.Id
            }).ToList()
        };
        db.AddRange(college, major, administrativeClass, course, term);
        db.AddRange(tasks);
        db.AddRange(students);
        db.Add(sheet);
        await db.SaveChangesAsync();

        return (term, sheet);
    }

    [Fact]
    public async Task SubmittingCourseGradeSheet_LoadsCourseForNotificationAndReturnsSuccess()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "计算机学院" };
        var collegeAdminRole = new ApplicationRole
        {
            Id = Guid.NewGuid(),
            Name = SystemRoles.CollegeAdmin,
            NormalizedName = SystemRoles.CollegeAdmin.ToUpperInvariant()
        };
        var collegeAdmin = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "college-admin",
            NormalizedUserName = "COLLEGE-ADMIN",
            DisplayName = "学院管理员",
            CollegeId = college.Id
        };
        var major = new Major
        {
            Code = "080901",
            Name = "计算机科学与技术",
            CollegeId = college.Id,
            DegreeType = "工学学士"
        };
        var administrativeClass = new AdministrativeClass
        {
            Code = "CS2026-01",
            Name = "计科 2026-1 班",
            MajorId = major.Id,
            Grade = 2026
        };
        var term = new AcademicTerm
        {
            Code = "2026-1",
            Name = "2026—2027 学年第一学期",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 20)
        };
        var course = new Course
        {
            Code = "CS101",
            Name = "程序设计基础",
            CollegeId = college.Id,
            Credits = 4,
            TotalHours = 64,
            LectureHours = 48,
            PracticeHours = 16,
            Nature = CourseNature.MajorRequired,
            AssessmentMethod = AssessmentMethod.Examination
        };
        var task = new TeachingTask
        {
            TaskNumber = "2026-1-CS101-01",
            Name = "程序设计基础教学班",
            AcademicTermId = term.Id,
            CourseId = course.Id,
            Capacity = 60,
            Status = TeachingTaskStatus.Published
        };
        var studentUser = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "202601001",
            NormalizedUserName = "202601001",
            DisplayName = "学生 1"
        };
        var student = new Student
        {
            StudentNumber = "202601001",
            Name = "学生 1",
            AdministrativeClassId = administrativeClass.Id,
            UserId = studentUser.Id,
            EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1)
        };
        var sheet = new GradeSheet
        {
            TeachingTaskId = task.Id,
            RegularWeight = 40,
            FinalWeight = 60,
            Records =
            [
                new GradeRecord
                {
                    StudentId = student.Id,
                    RegularScore = 80,
                    FinalScore = 90
                }
            ]
        };
        db.AddRange(
            college,
            collegeAdminRole,
            collegeAdmin,
            new IdentityUserRole<Guid>
            {
                UserId = collegeAdmin.Id,
                RoleId = collegeAdminRole.Id
            },
            major,
            administrativeClass,
            term,
            course,
            task,
            studentUser,
            student,
            sheet);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var reviewScope = new AllScope();
        var controller = new GradesController(db, reviewScope);
        var recordId = sheet.Records.Single().Id;
        var partialResult = await controller.PartialSubmit(
            sheet.Id,
            new GradePartialSubmitRequest(
                [recordId],
                RegularScore: true,
                FinalScore: false,
                GradeItemIds: null),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(partialResult);
        Assert.Equal(
            GradeScoreComponentType.RegularScore,
            await db.GradeScoreSubmissions
                .Where(x => x.GradeRecordId == recordId)
                .Select(x => x.ComponentType)
                .SingleAsync());

        var lockedUpdate = await controller.UpdateRecords(
            sheet.Id,
            new GradeRecordsRequest(
            [
                new GradeRecordRequest(
                    recordId, 81, 90, null, GradeExamStatus.Normal, null)
            ]),
            CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(lockedUpdate);

        var unlockedUpdate = await controller.UpdateRecords(
            sheet.Id,
            new GradeRecordsRequest(
            [
                new GradeRecordRequest(
                    recordId, 80, 91, null, GradeExamStatus.Normal, null)
            ]),
            CancellationToken.None);
        Assert.IsType<NoContentResult>(unlockedUpdate);

        await AssertNotificationRollbackAsync(db, () => controller.SubmitRecords(
            sheet.Id, new GradeRecordBatchRequest([recordId]), default));
        Assert.False(await db.GradeSubmissionBatches.AnyAsync());
        Assert.False(await db.GradeScoreSubmissions.AnyAsync(x => x.GradeSubmissionBatchId != null));
        var batchSubmit = await controller.SubmitRecords(
            sheet.Id,
            new GradeRecordBatchRequest([recordId]),
            CancellationToken.None);
        Assert.IsType<OkObjectResult>(batchSubmit);
        var batchId = await db.GradeSubmissionBatches
            .Where(x => x.GradeSheetId == sheet.Id)
            .Select(x => x.Id)
            .SingleAsync();
        var submittedFilter = Assert.IsType<OkObjectResult>(
            await controller.GetSheets(null, GradeSheetStatus.Submitted));
        Assert.Equal(
            1,
            Assert.IsType<PagedResult<object>>(submittedFilter.Value).Total);
        Assert.IsType<ConflictObjectResult>(
            await controller.Submit(sheet.Id, CancellationToken.None));
        var studentController = new GradesController(db, new StudentScope(studentUser.Id));
        Assert.IsType<ForbidResult>(await studentController.GetCourseStatistics(sheet.Id, default));
        Assert.IsType<NoContentResult>(
            await controller.ApproveSubmissionBatch(batchId, CancellationToken.None));
        Assert.Equal(reviewScope.Current.UserId, await db.GradeSubmissionBatches
            .Where(x => x.Id == batchId).Select(x => x.ReviewedByUserId).SingleAsync());
        var publisher = new GradesController(db, reviewScope,
            studentAcademicStatistics: new StudentAcademicStatisticsService(db, NoOpAppCache.Instance));
        await AssertNotificationRollbackAsync(db, () => publisher.PublishSubmissionBatch(batchId, default));
        Assert.Equal(GradeSheetStatus.Approved, await db.GradeSubmissionBatches.Select(x => x.Status).SingleAsync());
        Assert.Null(await db.GradeRecords.Select(x => x.PublishedAt).SingleAsync());
        Assert.False(await db.StudentAcademicStatistics.AnyAsync());
        Assert.False(await db.StudentAcademicTermStatistics.AnyAsync());
        Assert.IsType<NoContentResult>(await publisher.PublishSubmissionBatch(batchId, default));
        Assert.Equal(student.Id, await db.StudentAcademicStatistics.Select(x => x.StudentId).SingleAsync());
        Assert.Equal(student.Id, await db.StudentAcademicTermStatistics.Select(x => x.StudentId).SingleAsync());
        Assert.IsType<OkObjectResult>(await studentController.GetCourseStatistics(sheet.Id, default));
        Assert.IsType<ConflictObjectResult>(await controller.PublishSubmissionBatch(batchId, default));
        Assert.Equal(
            GradeSheetStatus.Draft,
            await db.GradeSheets.Where(x => x.Id == sheet.Id)
                .Select(x => x.Status)
                .SingleAsync());
        Assert.NotNull(await db.GradeRecords.Where(x => x.Id == recordId)
            .Select(x => x.PublishedAt)
            .SingleAsync());
        var transcriptResult = Assert.IsType<OkObjectResult>(
            await new GradesController(db, new StudentScope(studentUser.Id))
                .GetStudentTranscript(null, CancellationToken.None));
        Assert.Single(ReadItems(transcriptResult.Value!, "Records"));

        var result = await controller.Submit(
            sheet.Id,
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(
            GradeSheetStatus.Submitted,
            await db.GradeSheets.Where(x => x.Id == sheet.Id)
                .Select(x => x.Status)
                .SingleAsync());
        Assert.Equal(
            $"/grades?sheetId={sheet.Id}",
            await db.Notifications.Where(x => x.Title == "成绩单待审核")
                .Select(x => x.LinkUrl)
                .SingleAsync());

        Assert.IsType<NoContentResult>(await controller.Return(sheet.Id, new GradeReviewRequest("请修改"), CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.Submit(sheet.Id, CancellationToken.None));
        var secondScope = new AllScope();
        Assert.IsType<NoContentResult>(await new GradesController(db, secondScope).Approve(sheet.Id, CancellationToken.None));
        var reviews = await db.ApprovalReviewEvents.Where(x => x.Type == "GradeSheet" && x.ApprovalId == sheet.Id).OrderBy(x => x.ReviewedAt).ToListAsync();
        Assert.Equal(2, reviews.Count);
        Assert.Equal(reviewScope.Current.UserId, reviews[0].ReviewerUserId);
        Assert.False(reviews[0].Approved);
        Assert.Equal("请修改", reviews[0].Comment);
        Assert.Equal(secondScope.Current.UserId, reviews[1].ReviewerUserId);
        Assert.True(reviews[1].Approved);
        var history = await new ApprovalsController(db, reviewScope).GetReviewed();
        var reviewedItems = Assert.IsType<ApprovalReviewedResult>(Assert.IsType<OkObjectResult>(history.Result).Value).Items;
        Assert.Contains(reviewedItems, x => x.Id == sheet.Id && x.Type == "GradeSheet" && x.Approved == false && x.Comment == "请修改");
        var secondHistory = await new ApprovalsController(db, secondScope).GetReviewed();
        var secondItems = Assert.IsType<ApprovalReviewedResult>(Assert.IsType<OkObjectResult>(secondHistory.Result).Value).Items;
        Assert.Single(secondItems, x => x.Id == sheet.Id && x.Type == "GradeSheet" && x.Approved == true);
        var remainingUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "remaining", DisplayName = "Remaining" };
        var remaining = new Student
        {
            StudentNumber = "202601002", Name = "Remaining", AdministrativeClassId = administrativeClass.Id,
            UserId = remainingUser.Id, EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1)
        };
        var pending = new GradeRecord { StudentId = remaining.Id, GradeSheetId = sheet.Id, TotalScore = 80 };
        db.AddRange(remainingUser, remaining, pending);
        await db.SaveChangesAsync();
        await AssertNotificationRollbackAsync(db, () => controller.Publish(sheet.Id, default));
        Assert.Equal(GradeSheetStatus.Approved, await db.GradeSheets.Select(x => x.Status).SingleAsync());
        Assert.Null(await db.GradeRecords.Where(x => x.Id == pending.Id).Select(x => x.PublishedAt).SingleAsync());
        var publishResult = await controller.Publish(
            sheet.Id,
            CancellationToken.None);

        Assert.IsType<NoContentResult>(publishResult);
        Assert.IsType<ConflictObjectResult>(await controller.Publish(sheet.Id, default));
        Assert.Single(await db.Notifications.Where(x => x.UserId == remainingUser.Id).ToListAsync());
        Assert.Single(await db.Notifications.Where(x =>
            x.UserId == studentUser.Id && x.Title == "成绩已发布").ToListAsync());
        Assert.Empty(await db.CourseGradeStatisticsRefreshJobs.ToListAsync());
        Assert.Empty(await db.BackgroundJobOutboxMessages.ToListAsync());
    }

    [Fact]
    public async Task StudentAcademicOverview_UsesAllPublishedGradesAndRanksPeers()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major { Code = "080901", Name = "计算机科学与技术", CollegeId = college.Id, DegreeType = "工学学士" };
        var administrativeClass = new AdministrativeClass { Code = "CS2026-01", Name = "计科 2026-1 班", MajorId = major.Id, Grade = 2026 };
        var course = new Course { Code = "CS101", Name = "程序设计基础", CollegeId = college.Id, Credits = 4, TotalHours = 64, LectureHours = 48, PracticeHours = 16, Nature = CourseNature.MajorRequired, AssessmentMethod = AssessmentMethod.Examination };
        var term = new AcademicTerm { Code = "2026-1", Name = "2026—2027 学年第一学期", AcademicYear = "2026-2027", Season = TermSeason.Autumn, StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 20) };
        var userId = Guid.NewGuid();
        var user = new ApplicationUser { Id = userId, UserName = "202601001", DisplayName = "学生 1" };
        var student = new Student { StudentNumber = "202601001", Name = "学生 1", UserId = userId, AdministrativeClassId = administrativeClass.Id, EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1) };
        var peer = new Student { StudentNumber = "202601002", Name = "学生 2", AdministrativeClassId = administrativeClass.Id, EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1) };
        var task = new TeachingTask { TaskNumber = "2026-1-CS101-01", Name = "程序设计基础教学班", AcademicTermId = term.Id, CourseId = course.Id, Capacity = 60, Status = TeachingTaskStatus.Closed };
        var experiment = new GradeItem { Name = "实验", Weight = 20, SortOrder = 0 };
        var sheet = new GradeSheet
        {
            TeachingTaskId = task.Id,
            Status = GradeSheetStatus.Published,
            RegularWeight = 30,
            FinalWeight = 50,
            Items = [experiment],
            Records =
            [
                new GradeRecord
                {
                    StudentId = student.Id,
                    RegularScore = 70,
                    FinalScore = 90,
                    TotalScore = 80,
                    GradePoint = 3.0m,
                    ItemScores = [new GradeItemScore { GradeItemId = experiment.Id, Score = 85 }]
                },
                new GradeRecord { StudentId = peer.Id, TotalScore = 90, GradePoint = 4.0m }
            ]
        };
        db.AddRange(college, major, administrativeClass, course, term, user, student, peer, task, sheet);
        await db.SaveChangesAsync();
        await new StudentAcademicStatisticsService(db, NoOpAppCache.Instance)
            .RefreshForGradeSheetAsync(sheet.Id, CancellationToken.None);

        var result = Assert.IsType<OkObjectResult>(await new GradesController(
            db,
            new StudentScope(userId)).GetStudentAcademicOverview(CancellationToken.None));
        var metrics = result.Value!.GetType().GetProperty("Metrics")!.GetValue(result.Value)!;
        var gpa = metrics.GetType().GetProperty("Gpa")!.GetValue(metrics)!;
        var classRank = gpa.GetType().GetProperty("ClassRank")!.GetValue(gpa)!;
        var trend = ((System.Collections.IEnumerable)result.Value.GetType()
            .GetProperty("TermTrend")!.GetValue(result.Value)!).Cast<object>().ToList();

        Assert.Equal(3.0m, gpa.GetType().GetProperty("Value")!.GetValue(gpa));
        Assert.Equal(2, classRank.GetType().GetProperty("Rank")!.GetValue(classRank));
        Assert.Equal(2, classRank.GetType().GetProperty("PeerCount")!.GetValue(classRank));
        var firstTerm = Assert.Single(trend);
        Assert.Equal("2026—2027 学年第一学期", firstTerm.GetType().GetProperty("TermName")!.GetValue(firstTerm));
        Assert.Equal(3.0m, firstTerm.GetType().GetProperty("Gpa")!.GetValue(firstTerm));

        var transcriptResult = Assert.IsType<OkObjectResult>(await new GradesController(
            db,
            new StudentScope(userId)).GetStudentTranscript(term.Id, CancellationToken.None));
        var transcriptRecord = Assert.Single(ReadItems(transcriptResult.Value!, "Records"));
        Assert.Equal(70m, transcriptRecord.GetType().GetProperty("RegularScore")!.GetValue(transcriptRecord));
        Assert.Equal(30m, transcriptRecord.GetType().GetProperty("RegularWeight")!.GetValue(transcriptRecord));
        Assert.Equal(90m, transcriptRecord.GetType().GetProperty("FinalScore")!.GetValue(transcriptRecord));
        Assert.Equal(50m, transcriptRecord.GetType().GetProperty("FinalWeight")!.GetValue(transcriptRecord));
        var itemScore = Assert.Single(ReadItems(transcriptRecord, "ItemScores"));
        Assert.Equal("实验", itemScore.GetType().GetProperty("Name")!.GetValue(itemScore));
        Assert.Equal(20m, itemScore.GetType().GetProperty("Weight")!.GetValue(itemScore));
        Assert.Equal(85m, itemScore.GetType().GetProperty("Score")!.GetValue(itemScore));
    }

    private static int ReadInt(object value, string property) =>
        (int)value.GetType().GetProperty(property)!.GetValue(value)!;

    private static List<object> ReadItems(object value, string property) =>
        ((System.Collections.IEnumerable)value.GetType().GetProperty(property)!
            .GetValue(value)!).Cast<object>().ToList();

    private sealed class FixedScope(CurrentUserScope current) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = current;
    }

    private sealed class AllScope : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(),
            "测试管理员",
            null,
            DataScope.All,
            new HashSet<string>([SystemRoles.SuperAdmin]));
    }

    private sealed class StudentScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId,
            "测试学生",
            null,
            DataScope.Self,
            new HashSet<string>([SystemRoles.Student]));
    }
}
