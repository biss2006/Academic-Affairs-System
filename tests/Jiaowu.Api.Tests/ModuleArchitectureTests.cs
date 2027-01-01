using System.Text.RegularExpressions;

namespace Jiaowu.Api.Tests;

public sealed class ModuleArchitectureTests
{
    private static readonly Regex WriteCall = new(
        @"\b(?:SaveChanges|ExecuteUpdate|ExecuteDelete|ExecuteSql(?:Raw|Interpolated)?)(?:Async)?\s*\(");

    private static readonly Regex TrackedChange = new(
        @"\b(?:db|context)\s*\.\s*(?:(?:\w+|Set<[^>]+>\(\))\s*\.\s*)?(?:Add|Remove|Update|Attach)(?:Range)?(?:Async)?\s*\(");

    private static IEnumerable<(string Path, string Source)> Sources(string directory)
    {
        var assembly = typeof(ModuleArchitectureTests).Assembly;
        var files = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(directory + "/", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(file)
                ?? throw new InvalidOperationException(file));
            yield return (file.Replace('\\', '/'), reader.ReadToEnd());
        }
    }

    [Fact]
    public void InfrastructureDoesNotDependOnControllers()
    {
        foreach (var (file, source) in Sources("Infrastructure"))
            Assert.False(Regex.IsMatch(source, @"\bJiaowu\s*\.\s*Api\s*\.\s*Controllers\b"), file);
    }

    [Fact]
    public void ControllerDatabaseWritesDoNotExpand()
    {
        // Existing saves only. Remove the allowance when its workflow moves into a module.
        var limits = new Dictionary<string, int>
        {
            ["ApprovalAttachmentPoliciesController.cs"] = 1,
            ["ApprovalAttachmentStorageController.cs"] = 1,
            ["BusinessSettingsController.cs"] = 2,
            ["CourseGroupsController.cs"] = 2,
            ["FilePreviewController.cs"] = 1,
            ["LicensesController.cs"] = 1,
            ["NavigationPreferencesController.cs"] = 2,
            ["NotificationSettingsController.cs"] = 1,
            ["PortalAnnouncementsController.cs"] = 2,
            ["VenueDisplayAnnouncementsController.cs"] = 3
        };
        foreach (var (file, source) in Sources("Controllers"))
        {
            var limit = limits.GetValueOrDefault(file["Controllers/".Length..]);
            var count = WriteCall.Matches(source).Count;
            Assert.True(count <= limit, $"{file} has {count} database writes, expected at most {limit}");
            if (limit == 0) Assert.False(TrackedChange.IsMatch(source), file);
        }
    }

    [Theory]
    [InlineData("db.Students.AddRange(rows)")]
    [InlineData("db.Set<Student>().Remove(student)")]
    [InlineData("context.UpdateAsync(row)")]
    [InlineData("db.Database.ExecuteSqlRawAsync(sql)")]
    [InlineData("query.ExecuteDelete()")]
    public void RecognizesDatabaseChanges(string statement) =>
        Assert.True(WriteCall.IsMatch(statement) || TrackedChange.IsMatch(statement));

    [Fact]
    public void ModuleSourcesRespectLayerAndContractBoundaries()
    {
        var graph = new Dictionary<string, HashSet<string>>();
        foreach (var (file, source) in Sources("Modules"))
        {
            var path = file.Split('/');
            var module = path[1];
            var layer = path[2];
            if (!graph.ContainsKey(module)) graph[module] = [];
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
                {
                    Assert.True(target == "Contracts", $"{file} -> {match.Value}");
                    graph[module].Add(match.Groups[1].Value);
                }
                else if (layer is "Domain" or "Contracts")
                    Assert.True(target == layer, $"{file} -> {match.Value}");
            }

            if (path.Contains("Queries"))
            {
                Assert.DoesNotContain(".Application.Commands", source);
                Assert.False(WriteCall.IsMatch(source) || TrackedChange.IsMatch(source), file);
            }
        }
        AssertAcyclic(graph);
    }

    private static void AssertAcyclic(Dictionary<string, HashSet<string>> graph)
    {
        var completed = new HashSet<string>();
        var path = new List<string>();
        foreach (var module in graph.Keys) Visit(module);

        void Visit(string module)
        {
            if (completed.Contains(module)) return;
            Assert.False(path.Contains(module), $"Module cycle: {string.Join(" -> ", path.Append(module))}");
            path.Add(module);
            foreach (var dependency in graph[module]) Visit(dependency);
            path.RemoveAt(path.Count - 1);
            completed.Add(module);
        }
    }
}
