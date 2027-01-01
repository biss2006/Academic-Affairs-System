using Jiaowu.Api.Modules.Identity.Contracts;
using System.Security.Claims;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class NavigationPreferencesControllerTests
{
    [Fact]
    public async Task Put_DeduplicatesAndPersistsFavoriteOrder()
    {
        await using var fixture = await PreferenceFixture.CreateAsync();
        var controller = fixture.CreateController();

        var result = await controller.Put(
            new NavigationPreferenceUpdateRequest(
                ["grades", "my-timetable", "grades"]),
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<NavigationPreferenceResponse>(ok.Value);
        Assert.True(response.IsCustomized);
        Assert.Equal(["grades", "my-timetable"], response.FavoriteItemIds);

        fixture.Db.ChangeTracker.Clear();
        var stored = await fixture.Db.UserNavigationPreferences.SingleAsync();
        Assert.Contains("grades", stored.ConfigurationJson);

        var getResult = await fixture.CreateController().Get(CancellationToken.None);
        var getOk = Assert.IsType<OkObjectResult>(getResult.Result);
        var getResponse = Assert.IsType<NavigationPreferenceResponse>(getOk.Value);
        Assert.Equal(["grades", "my-timetable"], getResponse.FavoriteItemIds);

        var resetResult = await fixture.CreateController().Reset(CancellationToken.None);
        var resetOk = Assert.IsType<OkObjectResult>(resetResult.Result);
        var resetResponse = Assert.IsType<NavigationPreferenceResponse>(resetOk.Value);
        Assert.False(resetResponse.IsCustomized);
        Assert.Empty(await fixture.Db.UserNavigationPreferences.ToListAsync());
    }

    [Fact]
    public async Task Put_RejectsMoreThanTwelveFavorites()
    {
        await using var fixture = await PreferenceFixture.CreateAsync();
        var controller = fixture.CreateController();
        var ids = Enumerable.Range(1, 13).Select(x => $"menu-{x}").ToArray();

        var result = await controller.Put(
            new NavigationPreferenceUpdateRequest(ids),
            CancellationToken.None);

        Assert.IsType<ObjectResult>(result.Result);
        Assert.False(controller.ModelState.IsValid);
        Assert.Empty(await fixture.Db.UserNavigationPreferences.ToListAsync());
    }

    private sealed class PreferenceFixture(
        SqliteConnection connection,
        AppDbContext db,
        Guid userId) : IAsyncDisposable
    {
        public AppDbContext Db { get; } = db;

        public static async Task<PreferenceFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options;
            var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var user = new ApplicationUser
            {
                UserName = "preference-user",
                NormalizedUserName = "PREFERENCE-USER",
                DisplayName = "偏好测试用户",
                SecurityStamp = Guid.NewGuid().ToString("D")
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return new PreferenceFixture(connection, db, user.Id);
        }

        public NavigationPreferencesController CreateController()
        {
            var controller = new NavigationPreferencesController(Db)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(
                            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
                            "test"))
                    }
                }
            };
            return controller;
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
