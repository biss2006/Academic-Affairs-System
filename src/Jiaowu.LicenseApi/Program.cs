using System.Security.Cryptography;
using System.Text;
using Jiaowu.Licensing;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "jiaowu-license-api" }));
app.MapPost("/api/licenses/issue", async (HttpRequest request, LicenseIssueRequest input, IConfiguration config) =>
{
    var expected = config["Licensing:ApiKey"];
    var supplied = request.Headers["X-License-Api-Key"].ToString();
    if (string.IsNullOrWhiteSpace(expected) || !FixedTimeEquals(supplied, expected))
        return Results.Unauthorized();
    if (string.IsNullOrWhiteSpace(input.MachineCode) || input.MachineCode.Length > 64 || input.Years is < 1 or > 30 || input.MaintenanceOrganization?.Length > 200)
        return Results.BadRequest(new { message = "MachineCode is required, years must be 1 through 30, and maintenance organization must be at most 200 characters." });

    var keyPath = config["Licensing:PrivateKeyPath"];
    if (string.IsNullOrWhiteSpace(keyPath) || !File.Exists(keyPath))
        return Results.Problem("The signing key is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);

    var now = DateTime.UtcNow;
    var type = input.IsAnnual ? "Annual" : "Custom";
    var code = LicenseCryptography.CreateCode(
        new LicensePayload(input.MachineCode, now, now.AddYears(input.IsAnnual ? 1 : input.Years), type, input.MaintenanceOrganization?.Trim()),
        await File.ReadAllTextAsync(keyPath));
    return Results.Ok(new LicenseIssueResponse(code, type, now.AddYears(input.IsAnnual ? 1 : input.Years)));
});

app.Run();

static bool FixedTimeEquals(string supplied, string expected)
{
    var left = Encoding.UTF8.GetBytes(supplied);
    var right = Encoding.UTF8.GetBytes(expected);
    return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
}

public sealed record LicenseIssueRequest(string MachineCode, int Years, bool IsAnnual = false, string? MaintenanceOrganization = null);
public sealed record LicenseIssueResponse(string ActivationCode, string Type, DateTime ExpiresAtUtc);
