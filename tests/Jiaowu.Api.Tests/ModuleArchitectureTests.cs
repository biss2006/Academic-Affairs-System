using System.Text.RegularExpressions;

namespace Jiaowu.Api.Tests;

public sealed class ModuleArchitectureTests
{
    [Fact]
    public void ModuleSourcesRespectLayerAndContractBoundaries()
    {
        var assembly = typeof(ModuleArchitectureTests).Assembly;
        var files = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("Modules/", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(file)
                ?? throw new InvalidOperationException(file));
            var source = reader.ReadToEnd();
            var path = file.Replace('\\', '/').Split('/');
            var module = path[1];
            var layer = path[2];
            var expected = "Jiaowu.Api." + string.Join('.', path[..^1]);
            Assert.True(source.Contains($"namespace {expected};", StringComparison.Ordinal), file);
            Assert.DoesNotContain("Jiaowu.Api.Controllers", source);
            Assert.DoesNotContain("Microsoft.AspNetCore.Mvc", source);
            if (layer is "Domain" or "Contracts")
            {
                Assert.DoesNotContain("Jiaowu.Api.Infrastructure", source);
                Assert.DoesNotContain("Microsoft.EntityFrameworkCore", source);
            }

            foreach (Match match in Regex.Matches(source, @"\bModules\.(\w+)\.(\w+)"))
            {
                var target = match.Groups[2].Value;
                if (match.Groups[1].Value != module)
                    Assert.True(target == "Contracts", $"{file} -> {match.Value}");
                else if (layer is "Domain" or "Contracts")
                    Assert.True(target == layer, $"{file} -> {match.Value}");
            }

            if (expected.EndsWith(".Application.Queries", StringComparison.Ordinal))
            {
                Assert.DoesNotContain(".Application.Commands", source);
                Assert.DoesNotMatch(@"\b(SaveChanges|ExecuteUpdate|ExecuteDelete)(Async)?\s*\(", source);
            }
        }
    }
}
