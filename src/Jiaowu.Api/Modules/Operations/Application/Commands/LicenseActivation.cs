using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Licensing;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Operations.Contracts;

namespace Jiaowu.Api.Modules.Operations.Application.Commands;

internal abstract record ActivationOutcome
{
    internal sealed record Activated(LicenseStatus Status) : ActivationOutcome;
    internal sealed record Invalid(string Message) : ActivationOutcome;
    internal sealed record Unavailable(string Message) : ActivationOutcome;
    internal sealed record RemoteFailure(string Message) : ActivationOutcome;
}

internal sealed class LicenseActivation(AppDbContext db, IConfiguration configuration, IHttpClientFactory httpClientFactory)
{
    private const string StoredCodePrefix = "JWL:";
    private const int CodeChunkSize = 70;

    public async Task<LicenseStatus> GetStatus(CancellationToken cancellationToken)
    {
        var machineCode = LicenseCryptography.GetMachineCode();
        var code = await ReadStoredCode(cancellationToken);
        var publicKey = GetPublicKey();
        if (code is null || publicKey is null || !LicenseCryptography.TryVerify(code, publicKey, out var payload) || payload is null)
            return new LicenseStatus(machineCode, false, null, null, false, null);

        var bound = string.Equals(payload.MachineCode, machineCode, StringComparison.Ordinal);
        var expired = payload.ExpiresAtUtc <= DateTime.UtcNow;
        return new LicenseStatus(machineCode, bound, payload.ExpiresAtUtc, payload.Type, expired, payload.MaintenanceOrganization);
    }

    public async Task<ActivationOutcome> OnlineActivate(OnlineLicenseRequest request, CancellationToken cancellationToken)
    {
        var endpoint = configuration["Licensing:OnlineApiUrl"];
        var apiKey = configuration["Licensing:OnlineApiKey"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(apiKey))
            return new ActivationOutcome.Unavailable(SharedResourceText.Get("Licenses.Messages.OnlineServiceNotConfigured"));
        var organization = request.MaintenanceOrganization?.Trim();
        if (string.IsNullOrWhiteSpace(organization) || organization.Length > 200)
            return new ActivationOutcome.Invalid(SharedResourceText.Get("Licenses.Messages.MaintenanceOrganizationRequired"));
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(uri, "/api/licenses/issue"));
        message.Headers.Add("X-License-Api-Key", apiKey);
        message.Content = System.Net.Http.Json.JsonContent.Create(new OnlineLicenseIssueRequest(
            LicenseCryptography.GetMachineCode(), request.Years, request.IsAnnual, organization));
        using var response = await httpClientFactory.CreateClient("LicenseIssuance").SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new ActivationOutcome.RemoteFailure(SharedResourceText.Get("Licenses.Messages.OnlineServiceFailed", (int)response.StatusCode));
        }
        var issued = await response.Content.ReadFromJsonAsync<OnlineLicenseIssueResponse>(cancellationToken: cancellationToken);
        if (issued is null || string.IsNullOrWhiteSpace(issued.ActivationCode))
            return new ActivationOutcome.RemoteFailure(SharedResourceText.Get("Licenses.Messages.MissingActivationCode"));
        return await Activate(new ActivateLicenseRequest(issued.ActivationCode), cancellationToken);
    }

    public async Task<ActivationOutcome> Activate(
        ActivateLicenseRequest request, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim();
        var publicKey = GetPublicKey();
        if (publicKey is null)
            return new ActivationOutcome.Unavailable(SharedResourceText.Get("Licenses.Messages.PublicKeyMissing"));
        if (!LicenseCryptography.TryVerify(code, publicKey, out var payload) || payload is null)
            return new ActivationOutcome.Invalid(SharedResourceText.Get("Licenses.Messages.InvalidSignature"));
        if (!string.Equals(payload.MachineCode, LicenseCryptography.GetMachineCode(), StringComparison.Ordinal))
            return new ActivationOutcome.Invalid(SharedResourceText.Get("Licenses.Messages.MachineMismatch"));
        if (payload.ExpiresAtUtc <= DateTime.UtcNow)
            return new ActivationOutcome.Invalid(SharedResourceText.Get("Licenses.Messages.Expired"));

        var previous = await db.SystemFeatureSettings
            .Where(x => x.Key.StartsWith(StoredCodePrefix))
            .ToListAsync(cancellationToken);
        db.SystemFeatureSettings.RemoveRange(previous);
        for (var offset = 0; offset < code.Length; offset += CodeChunkSize)
        {
            var index = offset / CodeChunkSize;
            var chunk = code.Substring(offset, Math.Min(CodeChunkSize, code.Length - offset));
            db.SystemFeatureSettings.Add(new SystemFeatureSetting
            {
                Key = $"{StoredCodePrefix}{index:D4}:{chunk}",
                IsEnabled = true
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        return new ActivationOutcome.Activated(new LicenseStatus(LicenseCryptography.GetMachineCode(), true,
            payload.ExpiresAtUtc, payload.Type, false, payload.MaintenanceOrganization));
    }

    private string? GetPublicKey()
    {
        var pem = configuration["Licensing:PublicKeyPem"];
        if (!string.IsNullOrWhiteSpace(pem)) return pem;
        var path = configuration["Licensing:PublicKeyPath"];
        return !string.IsNullOrWhiteSpace(path) && System.IO.File.Exists(path)
            ? System.IO.File.ReadAllText(path)
            : null;
    }

    private async Task<string?> ReadStoredCode(CancellationToken cancellationToken)
    {
        var chunks = await db.SystemFeatureSettings.AsNoTracking()
            .Where(x => x.Key.StartsWith(StoredCodePrefix) && x.IsEnabled)
            .OrderBy(x => x.Key)
            .Select(x => x.Key)
            .ToListAsync(cancellationToken);
        return chunks.Count == 0 ? null : string.Concat(chunks.Select(x => x[(x.IndexOf(':', StoredCodePrefix.Length) + 1)..]));
    }
}
