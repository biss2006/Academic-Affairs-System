using Jiaowu.Api.Modules.AcademicCalendar.Contracts;
using System.Net;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.AcademicCalendar;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jiaowu.Api.Tests;

public sealed class AcademicCalendarSyncTests
{
    private sealed class SourceHandler(string mode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (mode == "timeout") throw new TaskCanceledException("Source timed out");
            if (mode == "network") throw new HttpRequestException("Source unavailable");
            if (mode == "success") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"year":2026,"papers":[],"days":[{"name":"元旦","date":"2026-01-01","isOffDay":true},{"name":"元旦","date":"2026-01-02","isOffDay":true},{"name":"元旦","date":"2026-01-04","isOffDay":false}]}""") });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{invalid") });
        }
    }

    [Theory]
    [InlineData("timeout", 502)]
    [InlineData("network", 502)]
    [InlineData("invalid", 400)]
    public async Task Failed_source_preserves_calendar_and_returns_a_handled_error(string mode, int status)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var term = new AcademicTerm { Code = "2026-F", Name = "2026 秋季", AcademicYear = "2026-2027", Season = TermSeason.Autumn, StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 31) };
        var existing = new AcademicCalendarEvent { AcademicTermId = term.Id, Title = "已有节假日", StartsOn = new DateOnly(2026, 10, 1), Source = AcademicCalendarEventSource.HolidayCn, SourceYear = 2026, IsOffDay = true };
        db.AddRange(term, existing);
        await db.SaveChangesAsync();
        using var http = new HttpClient(new SourceHandler(mode)) { BaseAddress = new Uri("https://example.test/") };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers();
        using var provider = services.BuildServiceProvider();
        var controller = new AcademicCalendarController(db, new HolidayCnClient(http)) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = provider } }
        };

        var preview = Assert.IsAssignableFrom<ObjectResult>(await controller.PreviewHolidays(2026, CancellationToken.None));
        Assert.Equal(status, preview.StatusCode);
        var sync = Assert.IsAssignableFrom<ObjectResult>(await controller.SyncHolidays(new HolidaySyncRequest(term.Id, 2026), CancellationToken.None));
        Assert.Equal(status, sync.StatusCode);
        db.ChangeTracker.Clear();
        var saved = await db.AcademicCalendarEvents.SingleAsync();
        Assert.Equal(existing.Id, saved.Id);
        Assert.Equal("已有节假日", saved.Title);
        Assert.True(saved.IsOffDay);
        Assert.True(saved.IsEnabled);
    }

    [Fact]
    public async Task Repeated_sync_replaces_only_the_selected_term_and_source_year()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var term = new AcademicTerm { Code = "2026-F", Name = "秋季", AcademicYear = "2026-2027", Season = TermSeason.Autumn, StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 31) };
        var otherTerm = new AcademicTerm { Code = "2026-S", Name = "春季", AcademicYear = "2025-2026", Season = TermSeason.Spring, StartDate = new DateOnly(2026, 2, 1), EndDate = new DateOnly(2026, 7, 1) };
        var old = new AcademicCalendarEvent { AcademicTermId = term.Id, Title = "旧同步数据", StartsOn = new DateOnly(2026, 1, 1), Source = AcademicCalendarEventSource.HolidayCn, SourceYear = 2026, IsOffDay = true };
        var manual = new AcademicCalendarEvent { AcademicTermId = term.Id, Title = "手工日程", StartsOn = new DateOnly(2026, 1, 1) };
        var nextYear = new AcademicCalendarEvent { AcademicTermId = term.Id, Title = "其他年份", StartsOn = new DateOnly(2027, 1, 1), Source = AcademicCalendarEventSource.HolidayCn, SourceYear = 2027, IsOffDay = true };
        var other = new AcademicCalendarEvent { AcademicTermId = otherTerm.Id, Title = "其他学期", StartsOn = new DateOnly(2026, 1, 1), Source = AcademicCalendarEventSource.HolidayCn, SourceYear = 2026, IsOffDay = true };
        db.AddRange(term, otherTerm, old, manual, nextYear, other);
        await db.SaveChangesAsync();
        using var http = new HttpClient(new SourceHandler("success")) { BaseAddress = new Uri("https://example.test/") };
        var controller = new AcademicCalendarController(db, new HolidayCnClient(http));
        for (var attempt = 0; attempt < 2; attempt++)
        {
            Assert.IsType<OkObjectResult>(await controller.SyncHolidays(new HolidaySyncRequest(term.Id, 2026), CancellationToken.None));
            db.ChangeTracker.Clear();
            var rows = await db.AcademicCalendarEvents.ToListAsync();
            Assert.Equal(5, rows.Count);
            Assert.DoesNotContain(rows, x => x.Id == old.Id);
            Assert.Contains(rows, x => x.Id == manual.Id && x.Title == manual.Title);
            Assert.Contains(rows, x => x.Id == nextYear.Id && x.Title == nextYear.Title);
            Assert.Contains(rows, x => x.Id == other.Id && x.Title == other.Title);
            var synced = rows.Where(x => x.AcademicTermId == term.Id && x.SourceYear == 2026 && x.Source == AcademicCalendarEventSource.HolidayCn).OrderBy(x => x.StartsOn).ToArray();
            Assert.Equal(2, synced.Length);
            Assert.Equal(new DateOnly(2026, 1, 1), synced[0].StartsOn);
            Assert.Equal(new DateOnly(2026, 1, 2), synced[0].EndsOn);
            Assert.True(synced[0].IsOffDay);
            Assert.Equal(new DateOnly(2026, 1, 4), synced[1].StartsOn);
            Assert.Null(synced[1].EndsOn);
            Assert.False(synced[1].IsOffDay);
        }
    }

    [Fact]
    public async Task Caller_cancellation_is_not_reported_as_a_source_failure()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
        using var http = new HttpClient(new SourceHandler("timeout")) { BaseAddress = new Uri("https://example.test/") };
        var controller = new AcademicCalendarController(db, new HolidayCnClient(http));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => controller.PreviewHolidays(2026, cancellation.Token));
    }
}
