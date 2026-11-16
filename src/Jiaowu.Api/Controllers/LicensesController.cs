using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Licensing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/licenses")]
public sealed class LicensesController(AppDbContext db, IConfiguration configuration, IHttpClientFactory httpClientFactory) : ControllerBase
{
    private const string StoredCodePrefix = "JWL:";
    private const int CodeChunkSize = 70;

    [AllowAnonymous]
    [HttpGet("status")]
    public async Task<ActionResult<LicenseStatus>> GetStatus(CancellationToken cancellationToken)
    {
        var machineCode = LicenseCryptography.GetMachineCode();
        var code = await ReadStoredCode(cancellationToken);
        var publicKey = GetPublicKey();
        if (code is null || publicKey is null || !LicenseCryptography.TryVerify(code, publicKey, out var payload) || payload is null)
            return Ok(new LicenseStatus(machineCode, false, null, null, false, null));

        var bound = string.Equals(payload.MachineCode, machineCode, StringComparison.Ordinal);
        var expired = payload.ExpiresAtUtc <= DateTime.UtcNow;
        return Ok(new LicenseStatus(machineCode, bound, payload.ExpiresAtUtc, payload.Type, expired, payload.MaintenanceOrganization));
    }

    [Authorize(Roles = SystemRoles.SuperAdmin)]
    [HttpPost("online-activate")]
    public async Task<ActionResult<LicenseStatus>> OnlineActivate(OnlineLicenseRequest request, CancellationToken cancellationToken)
    {
        var endpoint = configuration["Licensing:OnlineApiUrl"];
        var apiKey = configuration["Licensing:OnlineApiKey"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(apiKey))
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "在线授权服务未配置（需要 HTTPS 地址和 API 密钥）。" });
        var organization = request.MaintenanceOrganization?.Trim();
        if (string.IsNullOrWhiteSpace(organization) || organization.Length > 200)
            return BadRequest(new { message = "请填写维护机构名称（最多 200 个字符）。" });
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(uri, "/api/licenses/issue"));
        message.Headers.Add("X-License-Api-Key", apiKey);
        message.Content = System.Net.Http.Json.JsonContent.Create(new OnlineLicenseIssueRequest(
            LicenseCryptography.GetMachineCode(), request.Years, request.IsAnnual, organization));
        using var response = await httpClientFactory.CreateClient("LicenseIssuance").SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
            return StatusCode(StatusCodes.Status502BadGateway, new { message = $"在线授权服务返回错误（{(int)response.StatusCode}）：{responseText}" });
        }
        var issued = await response.Content.ReadFromJsonAsync<OnlineLicenseIssueResponse>(cancellationToken: cancellationToken);
        if (issued is null || string.IsNullOrWhiteSpace(issued.ActivationCode))
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "在线授权服务没有返回激活码。" });
        var activated = await Activate(new ActivateLicenseRequest(issued.ActivationCode), cancellationToken);
        if (activated.Result is not null) return activated.Result;
        return Ok(new OnlineLicenseActivationResult(issued.ActivationCode, activated.Value!));
    }

    [Authorize(Roles = SystemRoles.SuperAdmin)]
    [HttpPost("activate")]
    public async Task<ActionResult<LicenseStatus>> Activate(
        ActivateLicenseRequest request, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim();
        var publicKey = GetPublicKey();
        if (publicKey is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "系统尚未配置授权公钥。" });
        if (!LicenseCryptography.TryVerify(code, publicKey, out var payload) || payload is null)
            return BadRequest(new { message = "授权码签名无效。" });
        if (!string.Equals(payload.MachineCode, LicenseCryptography.GetMachineCode(), StringComparison.Ordinal))
            return BadRequest(new { message = "授权码与当前机器码不匹配。" });
        if (payload.ExpiresAtUtc <= DateTime.UtcNow)
            return BadRequest(new { message = "授权码已过期。" });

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
        return Ok(new LicenseStatus(LicenseCryptography.GetMachineCode(), true,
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

public sealed record ActivateLicenseRequest(string Code);
public sealed record LicenseStatus(string MachineCode, bool IsLicensed, DateTime? ExpiresAt,
    string? Type, bool IsExpired, string? MaintenanceOrganization);
public sealed record OnlineLicenseRequest(int Years = 1, bool IsAnnual = true, string? MaintenanceOrganization = null);
public sealed record OnlineLicenseIssueRequest(string MachineCode, int Years, bool IsAnnual, string MaintenanceOrganization);
public sealed record OnlineLicenseIssueResponse(string ActivationCode, string Type, DateTime ExpiresAtUtc);
public sealed record OnlineLicenseActivationResult(string ActivationCode, LicenseStatus Status);
