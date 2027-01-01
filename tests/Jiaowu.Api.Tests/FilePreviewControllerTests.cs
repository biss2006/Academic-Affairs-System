using Jiaowu.Api.Modules.Operations.Contracts;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class FilePreviewControllerTests
{
    [Theory]
    [InlineData(FilePreviewMode.KkFileView, "https://viewer.example.test/onlinePreview")]
    [InlineData(FilePreviewMode.KkFileView, "https://viewer.example.test/")]
    [InlineData(FilePreviewMode.KkFileView, "https://viewer.example.test/index")]
    [InlineData(FilePreviewMode.KkFileView, "https://viewer.example.test/proxy/integrated?watermarkTxt=school")]
    [InlineData(FilePreviewMode.Wopi, "https://office.example.test/browser/view?lang=zh-CN")]
    [InlineData(FilePreviewMode.CustomUrl, "https://viewer.example.test/preview/{ext}?source={url}&name={name}")]
    public async Task LaunchesConfiguredProviderWithDocumentScopedTicket(FilePreviewMode mode, string endpoint)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        using var sessions = new FilePreviewSessions();
        var controller = new FilePreviewController(db, sessions)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "preview-user")], "test"))
                }
            }
        };
        var defaults = Assert.IsType<OkObjectResult>(await controller.Settings(default));
        var defaultSettings = JsonSerializer.SerializeToElement(defaults.Value);
        Assert.False(defaultSettings.GetProperty("Enabled").GetBoolean());
        Assert.Equal("", defaultSettings.GetProperty("Endpoint").GetString());
        var bytes = Encoding.UTF8.GetBytes("preview fixture");
        using var content = new MemoryStream(bytes);
        var file = new FormFile(content, 0, bytes.Length, "file", "归档台账.xlsx");
        Assert.IsType<NotFoundResult>(await controller.Create(file, default));
        Assert.IsType<NoContentResult>(await controller.SaveSettings(
            new FilePreviewRequest(true, mode, endpoint, "https://jiaowu.example.test/school"), default));
        var result = Assert.IsType<OkObjectResult>(await controller.Create(file, default));
        var launch = JsonSerializer.SerializeToElement(result.Value);
        var uri = new Uri(launch.GetProperty("url").GetString()!);
        var parameters = QueryHelpers.ParseQuery(uri.Query);

        Uri source;
        string ticket;
        if (mode == FilePreviewMode.Wopi)
        {
            source = new Uri(parameters["WOPISrc"].ToString());
            ticket = launch.GetProperty("form").GetProperty("access_token").GetString()!;
            Assert.False(parameters.ContainsKey("access_token"));
            Assert.Equal("zh-CN", parameters["lang"].ToString());
            var id = Guid.Parse(source.Segments[^1]);
            var metadata = Assert.IsType<JsonResult>(await controller.CheckFileInfo(id, ticket, default));
            var document = JsonSerializer.SerializeToElement(metadata.Value);
            Assert.Equal("归档台账.xlsx", document.GetProperty("BaseFileName").GetString());
            Assert.False(document.GetProperty("UserCanWrite").GetBoolean());
            Assert.Equal(bytes, Assert.IsType<FileContentResult>(await controller.GetFile(id, ticket, default)).FileContents);
            Assert.IsType<NotFoundResult>(await controller.GetFile(Guid.NewGuid(), ticket, default));
        }
        else
        {
            if (mode == FilePreviewMode.KkFileView)
            {
                Assert.Equal(endpoint.Contains("/proxy/") ? "/proxy/onlinePreview" : "/onlinePreview", uri.AbsolutePath);
                if (endpoint.Contains("watermarkTxt")) Assert.Equal("school", parameters["watermarkTxt"].ToString());
            }
            source = mode == FilePreviewMode.KkFileView
                ? new Uri(Encoding.UTF8.GetString(Convert.FromBase64String(parameters["url"].ToString())))
                : new Uri(parameters["source"].ToString());
            ticket = QueryHelpers.ParseQuery(source.Query)["ticket"].ToString();
            var id = Guid.Parse(source.Segments[^2].TrimEnd('/'));
            var fileName = source.Segments[^1];
            Assert.EndsWith(".xlsx", fileName);
            Assert.Equal(bytes, Assert.IsType<FileContentResult>(await controller.Download(id, fileName, ticket, default)).FileContents);
            Assert.IsType<NotFoundResult>(await controller.Download(id, fileName, "invalid", default));
            Assert.IsType<NotFoundResult>(await controller.Download(id, "other.xlsx", ticket, default));
            if (mode == FilePreviewMode.CustomUrl)
            {
                Assert.Equal("归档台账.xlsx", parameters["name"].ToString());
                Assert.Equal("/preview/xlsx", uri.AbsolutePath);
            }
        }
        Assert.StartsWith("/school/api/file-preview/", source.AbsolutePath);
        Assert.IsType<NoContentResult>(await controller.SaveSettings(
            new FilePreviewRequest(false, mode, endpoint, "https://jiaowu.example.test/school"), default));
        if (mode == FilePreviewMode.Wopi)
            Assert.IsType<NotFoundResult>(await controller.GetFile(Guid.Parse(source.Segments[^1]), ticket, default));
        else
            Assert.IsType<NotFoundResult>(await controller.Download(Guid.Parse(source.Segments[^2].TrimEnd('/')), source.Segments[^1], ticket, default));
    }
}
