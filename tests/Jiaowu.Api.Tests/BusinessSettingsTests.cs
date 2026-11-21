using Jiaowu.Api.Controllers;
using Jiaowu.Api.Infrastructure.Configuration;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Http;
using System.Text.Json;

namespace Jiaowu.Api.Tests;

public sealed class BusinessSettingsTests
{
    [Fact]
    public async Task Initial_configuration_is_persisted_and_saved_settings_override_it()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Branding:BrandName"] = "原品牌", ["Branding:InstitutionName"] = "原学校", ["Branding:ProductName"] = "原产品",
            ["Branding:ShortName"] = "简称", ["Branding:Tagline"] = "标语", ["Branding:Description"] = "介绍",
            ["OfficialDocuments:IssuingOffice"] = "原部门", ["OfficialDocuments:DocumentNumberPrefix"] = "OLD",
            ["GradeAppeals:WindowDays"] = "21"
        }).Build();
        var reader = new BusinessSettingsReader(db, configuration);
        await reader.InitializeAsync();
        await reader.InitializeAsync();
        Assert.Equal(21, (await db.BusinessSettings.SingleAsync()).GradeAppealWindowDays);
        var controller = new BusinessSettingsController(db, reader);
        var result = await controller.Put(new("新品牌", "新学校", "新产品", "新简称", "新标语", "新介绍", "新部门", "NEW", 30), CancellationToken.None);
        Assert.IsType<NoContentResult>(result);
        var nextRequest = new BusinessSettingsReader(db, configuration);
        Assert.Equal("新学校", nextRequest.Brand().InstitutionName);
        Assert.Equal("新部门", nextRequest.Document().IssuingOffice);
        Assert.Equal("NEW", nextRequest.Document().DocumentNumberPrefix);
        Assert.Equal(30, nextRequest.Read().GradeAppealWindowDays);
        Assert.Single(await db.BusinessSettings.ToListAsync());
        var publicController = new BusinessSettingsController(db, nextRequest) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        var manifest = Assert.IsType<JsonResult>(publicController.Manifest());
        var manifestJson = JsonSerializer.SerializeToElement(manifest.Value);
        Assert.Equal("新产品", manifestJson.GetProperty("name").GetString());
        Assert.Equal("新简称", manifestJson.GetProperty("short_name").GetString());
        Assert.Equal("no-store", publicController.Response.Headers.CacheControl.ToString());
    }
}
