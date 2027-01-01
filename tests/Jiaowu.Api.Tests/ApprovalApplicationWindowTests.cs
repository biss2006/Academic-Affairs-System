using Jiaowu.Api.Modules.StudentDisciplines.Contracts;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jiaowu.Api.Tests;

public sealed class ApprovalApplicationWindowTests
{
    [Fact]
    public async Task Settings_are_saved_in_utc_and_apply_at_the_expected_boundaries()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var controller = new ApprovalApplicationWindowsController(db);
        var start = DateTimeOffset.Parse("2026-12-01T08:00:00+08:00");
        var end = start.AddHours(1);
        Assert.True(await ApprovalApplicationWindowsController.IsOpenAsync(db, "StudentLeave", start.UtcDateTime, default));
        Assert.IsType<NoContentResult>(await controller.Put("StudentLeave", new(start, end), default));
        var list = Assert.IsType<ApprovalWindowSetting[]>(Assert.IsType<OkObjectResult>(await controller.List(default)).Value);
        Assert.Equal(ApprovalApplicationWindowsController.Types, list.Select(x => x.Type));
        var leave = list.Single(x => x.Type == "StudentLeave");
        Assert.Equal(start, leave.StartsAt);
        Assert.Equal(TimeSpan.Zero, leave.StartsAt?.Offset);
        Assert.Equal(end, leave.EndsAt);
        Assert.Null(list.Single(x => x.Type == "GradeAppeal").StartsAt);
        Assert.False(await ApprovalApplicationWindowsController.IsOpenAsync(db, "StudentLeave", start.UtcDateTime.AddTicks(-1), default));
        Assert.True(await ApprovalApplicationWindowsController.IsOpenAsync(db, "StudentLeave", start.UtcDateTime, default));
        Assert.True(await ApprovalApplicationWindowsController.IsOpenAsync(db, "StudentLeave", end.UtcDateTime.AddTicks(-1), default));
        Assert.False(await ApprovalApplicationWindowsController.IsOpenAsync(db, "StudentLeave", end.UtcDateTime, default));
        Assert.True(await ApprovalApplicationWindowsController.IsOpenAsync(db, "GradeAppeal", end.UtcDateTime, default));
        Assert.IsType<BadRequestObjectResult>(await controller.Put("StudentLeave", new(end, start), default));
        Assert.IsType<NotFoundResult>(await controller.Put("Unknown", new(null, null), default));
        Assert.IsType<BadRequestObjectResult>(await controller.Put("StudentLeave", new(start, start.ToUniversalTime()), default));
        Assert.IsType<NoContentResult>(await controller.Put("StudentLeave", new(start, null), default));
        Assert.True(await ApprovalApplicationWindowsController.IsOpenAsync(db, "StudentLeave", end.UtcDateTime, default));
        Assert.IsType<NoContentResult>(await controller.Put("StudentLeave", new(null, null), default));
        Assert.True(await ApprovalApplicationWindowsController.IsOpenAsync(db, "StudentLeave", end.UtcDateTime, default));
    }

    [Fact]
    public async Task Filter_blocks_submission_but_allows_discipline_review()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.ApprovalApplicationWindows.Add(new ApprovalApplicationWindow { ApprovalType = "StudentDiscipline", StartsAtUtc = DateTime.UtcNow.AddDays(1) });
        await db.SaveChangesAsync();
        await using var services = new ServiceCollection().AddSingleton(db).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        async Task<(bool nextCalled, IActionResult? result)> Invoke(StudentDisciplineState state)
        {
            var context = new ActionExecutingContext(action, [], new Dictionary<string, object?> { ["input"] = new TransitionInput(state, null) }, new object());
            var called = false;
            await new ApprovalWindowAttribute("StudentDiscipline").OnActionExecutionAsync(context, () => {
                called = true;
                return Task.FromResult(new ActionExecutedContext(action, [], new object()));
            });
            return (called, context.Result);
        }
        var blocked = await Invoke(StudentDisciplineState.Submitted);
        Assert.False(blocked.nextCalled);
        Assert.IsType<ConflictObjectResult>(blocked.result);
        var review = await Invoke(StudentDisciplineState.CollegeApproved);
        Assert.True(review.nextCalled);
        Assert.Null(review.result);
    }

    [Fact]
    public async Task Course_adjustment_filter_allows_saving_a_draft_after_the_window()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.ApprovalApplicationWindows.Add(new ApprovalApplicationWindow { ApprovalType = "CourseAdjustment", EndsAtUtc = DateTime.UtcNow.AddDays(-1) });
        await db.SaveChangesAsync();
        await using var services = new ServiceCollection().AddSingleton(db).BuildServiceProvider();
        var action = new ActionContext(new DefaultHttpContext { RequestServices = services }, new RouteData(), new ActionDescriptor());
        async Task<bool> IsAllowed(bool submit)
        {
            var request = new CourseAdjustmentRequest(Guid.NewGuid(), default, "reason", submit, null, null, null, null, null, null, null, null);
            var context = new ActionExecutingContext(action, [], new Dictionary<string, object?> { ["adjustment"] = request }, new object());
            var called = false;
            await new ApprovalWindowAttribute("CourseAdjustment").OnActionExecutionAsync(context, () => {
                called = true;
                return Task.FromResult(new ActionExecutedContext(action, [], new object()));
            });
            return called;
        }
        Assert.True(await IsAllowed(false));
        Assert.False(await IsAllowed(true));
    }
}
