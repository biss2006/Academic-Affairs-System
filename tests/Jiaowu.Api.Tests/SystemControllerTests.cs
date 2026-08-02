using Jiaowu.Api.Controllers;

namespace Jiaowu.Api.Tests;

public sealed class SystemControllerTests
{
    [Fact]
    public void GetVersion_ReturnsConfiguredApplicationVersion()
    {
        var response = new SystemController().GetVersion();

        Assert.Equal("1.0.0", response.Version);
    }
}
