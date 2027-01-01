using Jiaowu.Api.Modules.Notifications.Contracts;
using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jiaowu.Api.Tests;

public sealed class PortalAnnouncementsControllerTests
{
    [Fact]
    public async Task Public_list_and_detail_exclude_drafts_future_and_expired_announcements()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        PortalAnnouncement Make(string title) => new() { Title = title, Content = title, Category = "General", Publisher = "Office" };
        var visible = Make("Visible"); visible.IsPublished = true;
        var draft = Make("Draft");
        var future = Make("Future"); future.IsPublished = true; future.StartsAt = DateTime.UtcNow.AddDays(1);
        var expired = Make("Expired"); expired.IsPublished = true; expired.EndsAt = DateTime.UtcNow.AddDays(-1);
        db.AddRange(visible, draft, future, expired); await db.SaveChangesAsync();
        var controller = new PortalAnnouncementsController(db);
        var response = Assert.IsType<OkObjectResult>(await controller.List(null, null));
        var items = JsonSerializer.SerializeToElement(response.Value).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(visible.Id, Assert.Single(items).GetProperty("Id").GetGuid());
        Assert.IsType<OkObjectResult>(await controller.Detail(visible.Id, default));
        foreach (var hidden in new[] { draft, future, expired }) Assert.IsType<NotFoundResult>(await controller.Detail(hidden.Id, default));
        visible.IsPublished = false; await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await controller.Detail(visible.Id, default));
    }

    [Fact]
    public async Task Rich_format_round_trips_and_existing_plain_text_stays_plain()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var plain = new PortalAnnouncement { Title = "Old", Content = "Text <literal>", Category = "General", Publisher = "Office", IsPublished = true };
        db.Add(plain); await db.SaveChangesAsync();
        var controller = new PortalAnnouncementsController(db);
        var old = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await controller.Detail(plain.Id, default)).Value);
        Assert.False(old.GetProperty("IsRichText").GetBoolean());
        var request = new PortalAnnouncementRequest("New", "<p><strong>Important</strong></p>", "General", "Office", true, false, null, null, true);
        Assert.IsType<OkObjectResult>(await controller.Create(request, default));
        var item = await db.PortalAnnouncements.SingleAsync(x => x.Title == "New");
        var result = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await controller.Detail(item.Id, default)).Value);
        Assert.True(result.GetProperty("IsRichText").GetBoolean());
        Assert.Equal(request.Content, result.GetProperty("Content").GetString());
    }

    [Fact]
    public async Task Sqlite_upgrade_keeps_existing_announcement_as_plain_text()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var old = new PortalAnnouncement { Title = "Legacy", Content = "A < B", Category = "General", Publisher = "Office" };
        db.Add(old); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE PortalAnnouncements DROP COLUMN IsRichText;");
        var migrator = new DevelopmentSqliteMigrator(db, NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync(); await migrator.MigrateAsync();
        var restored = await db.PortalAnnouncements.SingleAsync(x => x.Id == old.Id);
        Assert.False(restored.IsRichText);
        Assert.Equal("A < B", restored.Content);
    }

    [Fact]
    public void Write_and_management_endpoints_require_manager_roles()
    {
        foreach (var name in new[] { "Manage", "Create", "Update" })
        {
            var method = typeof(PortalAnnouncementsController).GetMethod(name)!;
            var authorization = Assert.Single(method.GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>());
            Assert.Contains("SuperAdmin", authorization.Roles);
            Assert.Contains("AcademicAdmin", authorization.Roles);
        }
    }
}
