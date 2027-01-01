using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class BaseDataControllerTests : IAsyncDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly AppDbContext db;
    private readonly BaseDataController controller;

    public BaseDataControllerTests()
    {
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        db = new AppDbContext(options);
        db.Database.EnsureCreated();
        controller = new BaseDataController(db, NoOpAppCache.Instance, new ArchiveTestScope());
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(null, 20)]
    [InlineData(int.MaxValue, 100)]
    public async Task Incomplete_or_overflowing_pagination_returns_validation_errors(int? page, int? pageSize)
    {
        var classes = await controller.GetClasses(page, pageSize, null, null, null, null, null, default);
        var rooms = await controller.GetClassrooms(page, pageSize, null, null, null, null, null, null, default);
        foreach (var result in new[] { classes.Result, rooms.Result })
            Assert.IsAssignableFrom<ProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(result).Value);
    }

    [Fact]
    public async Task English_classroom_template_imports_under_Chinese_culture()
    {
        var campus = new Campus { Code = "C", Name = "校区" };
        db.AddRange(campus, new Building { CampusId = campus.Id, Code = "B", Name = "教学楼" });
        await db.SaveChangesAsync();
        var excel = new BaseDataExcelController(db, NoOpAppCache.Instance);
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new("en-US");
            var template = Assert.IsType<FileContentResult>(excel.DownloadTemplate("classrooms"));
            using var input = new MemoryStream(template.FileContents);
            using var book = new ClosedXML.Excel.XLWorkbook(input);
            var sheet = book.Worksheet("Data import");
            Assert.Equal("Code", sheet.Cell("A1").GetString());
            Assert.Equal("@", sheet.Cell("A2").Style.NumberFormat.Format);
            Assert.NotEmpty(sheet.DataValidations);
            string[] fields = ["001", "Room", "B", "30", "Lab", "Laboratory, Computer lab", "", "1", "Enabled"];
            for (var i = 0; i < fields.Length; i++) sheet.Cell(2, i + 1).Value = fields[i];
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            stream.Position = 0;
            var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "file", "rooms.xlsx");
            System.Globalization.CultureInfo.CurrentUICulture = new("zh-CN");
            var result = await excel.Import("classrooms", file, default);
            Assert.IsType<OkObjectResult>(result.Result);
            var room = await db.Classrooms.AsNoTracking().SingleAsync();
            Assert.Equal("001", room.Code);
            Assert.Equal(TeachingVenueNature.Laboratory | TeachingVenueNature.ComputerLab, room.TeachingVenueNature);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task SetCurrentTerm_clears_previous_current_in_one_save()
    {
        var previous = CreateTerm("2025-2026-2", true);
        var next = CreateTerm("2026-2027-1", false);
        db.AcademicTerms.AddRange(previous, next);
        await db.SaveChangesAsync();

        var result = await controller.SetCurrentTerm(next.Id, CancellationToken.None);

        Assert.Null(result.Result);
        db.ChangeTracker.Clear();
        Assert.False((await db.AcademicTerms.FindAsync(previous.Id))!.IsCurrent);
        Assert.True((await db.AcademicTerms.FindAsync(next.Id))!.IsCurrent);
        Assert.Equal(1, await db.AcademicTerms.CountAsync(x => x.IsCurrent));
    }

    [Fact]
    public async Task Archive_requires_switching_current_and_is_reversible()
    {
        var current = CreateTerm("2026-2027-1", true);
        var history = CreateTerm("2025-2026-2", false);
        db.AcademicTerms.AddRange(current, history);
        await db.SaveChangesAsync();

        var currentResult = await controller.ArchiveTerm(
            current.Id, CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(currentResult.Result);

        var archiveResult = await controller.ArchiveTerm(
            history.Id, CancellationToken.None);
        Assert.Null(archiveResult.Result);
        history = archiveResult.Value!;
        Assert.True(history.IsArchived);
        Assert.NotNull(history.ArchivedAt);
        Assert.True(history.IsEnabled);

        var unarchiveResult = await controller.UnarchiveTerm(
            history.Id, CancellationToken.None);
        Assert.Null(unarchiveResult.Result);
        history = unarchiveResult.Value!;
        Assert.False(history.IsArchived);
        Assert.Null(history.ArchivedAt);
    }

    [Fact]
    public async Task Archived_term_must_be_unarchived_before_becoming_current()
    {
        var current = CreateTerm("2026-2027-1", true);
        var archived = CreateTerm("2025-2026-2", false);
        archived.IsArchived = true;
        archived.ArchivedAt = DateTime.UtcNow;
        db.AcademicTerms.AddRange(current, archived);
        await db.SaveChangesAsync();

        var result = await controller.SetCurrentTerm(
            archived.Id, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.True(current.IsCurrent);
        Assert.False(archived.IsCurrent);
    }

    [Fact]
    public async Task Current_term_cannot_be_cleared_without_a_replacement()
    {
        var current = CreateTerm("2026-2027-1", true);
        db.AcademicTerms.Add(current);
        await db.SaveChangesAsync();

        var request = new TermRequest(
            current.Code,
            current.Name,
            true,
            current.AcademicYear,
            current.Season,
            current.StartDate,
            current.EndDate,
            false);
        var result = await controller.UpdateTerm(
            current.Id, request, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.True(current.IsCurrent);
    }

    [Fact]
    public async Task Import_requires_an_enabled_replacement_when_clearing_current_term()
    {
        var current = CreateTerm("2025-2026-2", true);
        db.Add(current);
        await db.SaveChangesAsync();

        async Task<ActionResult?> Import(params IReadOnlyList<object?>[] rows)
        {
            var bytes = Jiaowu.Api.Infrastructure.Excel.ExcelWorkbookHelper.Create("数据导入",
                ["编码", "名称", "学年", "学期季", "开始日期", "结束日期", "当前学期", "状态"], rows);
            using var stream = new MemoryStream(bytes);
            var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, stream.Length, "file", "terms.xlsx");
            var excel = new BaseDataExcelController(db, NoOpAppCache.Instance);
            return (await excel.Import("terms", file, default)).Result;
        }

        object?[] clear = [current.Code, "原学期", "2025-2026", "春季", "2026-02-01", "2026-07-01", "否", "启用"];
        object?[] next = ["2026-2027-1", "新学期", "2026-2027", "秋季", "2026-09-01", "2027-01-10", "是", "停用"];
        Assert.IsAssignableFrom<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(await Import(clear)).Value);
        Assert.IsAssignableFrom<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(await Import(clear, next)).Value);
        Assert.True((await db.AcademicTerms.AsNoTracking().SingleAsync()).IsCurrent);
        next[^1] = "启用";
        Assert.IsType<OkObjectResult>(await Import(clear, next));
        Assert.Equal("2026-2027-1", (await db.AcademicTerms.AsNoTracking().SingleAsync(x => x.IsCurrent)).Code);
    }

    private static AcademicTerm CreateTerm(string code, bool isCurrent) =>
        new()
        {
            Code = code,
            Name = code,
            AcademicYear = code[..9],
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 20),
            IsCurrent = isCurrent,
            IsEnabled = true
        };

    public async ValueTask DisposeAsync()
    {
        await db.DisposeAsync();
        await connection.DisposeAsync();
    }
}
