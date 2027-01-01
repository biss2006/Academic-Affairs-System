using System.Net;
using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Operations.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Jiaowu.Api.Tests;

public sealed class LicensesControllerTests
{
    [Fact]
    public async Task OnlineActivationDoesNotExposeUpstreamResponseOrChangeStoredSettingsOnFailure()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Licensing:OnlineApiUrl"] = "https://licensing.example.test",
            ["Licensing:OnlineApiKey"] = "test-placeholder"
        }).Build();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        using var client = new HttpClient(new UnavailableService());
        var controller = new LicensesController(db, configuration, new ClientFactory(client));

        var response = await controller.OnlineActivate(
            new OnlineLicenseRequest(MaintenanceOrganization: "Example Campus"), CancellationToken.None);

        var failure = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(502, failure.StatusCode);
        var message = JsonSerializer.SerializeToElement(failure.Value).GetProperty("message").GetString();
        Assert.Contains("503", message);
        Assert.DoesNotContain("private-diagnostic", message);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    private sealed class ClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("LicenseIssuance", name);
            return client;
        }
    }

    private sealed class UnavailableService : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("private-diagnostic")
            });
    }
}
