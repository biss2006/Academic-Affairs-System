using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/file-preview")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FilePreviewController(AppDbContext db, FilePreviewSessions sessions) : ControllerBase
{
    private static readonly Guid SettingsId = new("c0a34392-5002-4439-9e71-786249579aba");
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docx", ".docm", ".xls", ".xlsx", ".xlsm", ".xlsb", ".ppt", ".pptx", ".pptm", ".pps", ".ppsx",
        ".odt", ".ods", ".odp", ".wps", ".et", ".dps", ".rtf", ".csv", ".pdf"
    };

    [HttpGet("settings")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        var settings = await ReadSettings(ct);
        return Ok(new { settings.Enabled, settings.Mode, settings.Endpoint, settings.PublicBaseUrl });
    }

    [HttpPut("settings")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<IActionResult> SaveSettings(FilePreviewRequest request, CancellationToken ct)
    {
        var endpoint = request.Endpoint?.Trim() ?? "";
        var publicBaseUrl = request.PublicBaseUrl?.Trim().TrimEnd('/') ?? "";
        if (!Enum.IsDefined(request.Mode) ||
            (request.Enabled && (!TryHttps(publicBaseUrl, out var baseUri) || baseUri.Query.Length != 0 ||
                !ValidEndpoint(request.Mode, endpoint))))
            return BadRequest(new { message = SharedResourceText.Get("FilePreview.Messages.InvalidServiceConfiguration", "{url}") });
        var settings = await db.FilePreviewSettings.FindAsync([SettingsId], ct);
        if (settings is null)
        {
            settings = new FilePreviewSetting { Id = SettingsId };
            db.FilePreviewSettings.Add(settings);
        }
        settings.Enabled = request.Enabled;
        settings.Mode = request.Mode;
        settings.Endpoint = endpoint;
        settings.PublicBaseUrl = publicBaseUrl;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("availability")]
    public async Task<IActionResult> Availability(CancellationToken ct) =>
        Ok(new { enabled = (await ReadSettings(ct)).Enabled, maxFileBytes = FilePreviewSessions.MaxFileBytes });

    [HttpPost("sessions")]
    [EnableRateLimiting("file-preview")]
    [RequestSizeLimit(FilePreviewSessions.MaxFileBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = FilePreviewSessions.MaxFileBytes + 65536)]
    public async Task<IActionResult> Create([FromForm] IFormFile file, CancellationToken ct)
    {
        var settings = await ReadSettings(ct);
        if (!settings.Enabled) return NotFound();
        var name = Path.GetFileName(file.FileName.Replace('\\', '/'));
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (!Extensions.Contains(extension) || name.Length > 255 || name.Any(char.IsControl) ||
            file.Length is <= 0 or > FilePreviewSessions.MaxFileBytes)
            return BadRequest(new { message = SharedResourceText.Get("FilePreview.Messages.UnsupportedFormatOrSize") });
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Forbid();

        var id = Guid.NewGuid();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var root = settings.PublicBaseUrl + "/api/file-preview";
        var fileUrl = $"{root}/files/{id:N}/{id:N}{extension}?ticket={token}";
        var endpoint = settings.Endpoint.Replace("{ext}", Uri.EscapeDataString(extension[1..]), StringComparison.Ordinal);
        var expiry = DateTimeOffset.UtcNow.Add(FilePreviewSessions.Lifetime).ToUnixTimeMilliseconds();
        string url;
        switch (settings.Mode)
        {
            case FilePreviewMode.KkFileView:
                url = QueryHelpers.AddQueryString(KkFileViewEndpoint(endpoint), "url", Convert.ToBase64String(Encoding.UTF8.GetBytes(fileUrl)));
                break;
            case FilePreviewMode.Wopi:
                url = QueryHelpers.AddQueryString(endpoint, "WOPISrc", $"{root}/wopi/files/{id:N}");
                break;
            default:
                url = endpoint.Replace("{url}", Uri.EscapeDataString(fileUrl), StringComparison.Ordinal)
                    .Replace("{name}", Uri.EscapeDataString(name), StringComparison.Ordinal);
                break;
        }
        if (!await sessions.TryStoreAsync(id, token, name, userId, file, ct))
            return StatusCode(503, new { message = SharedResourceText.Get("FilePreview.Messages.ServiceBusy") });

        return Ok(new
        {
            url,
            form = settings.Mode == FilePreviewMode.Wopi
                ? new Dictionary<string, string> { ["access_token"] = token, ["access_token_ttl"] = expiry.ToString(System.Globalization.CultureInfo.InvariantCulture) }
                : null
        });
    }

    [AllowAnonymous]
    [HttpGet("files/{id:guid}/{fileName}")]
    [HttpHead("files/{id:guid}/{fileName}")]
    public async Task<IActionResult> Download(Guid id, string fileName, [FromQuery] string? ticket, CancellationToken ct)
    {
        var file = await ReadDocument(id, ticket, ct);
        if (file is null || fileName != $"{id:N}{Path.GetExtension(file.FileName).ToLowerInvariant()}") return NotFound();
        return DocumentResult(file);
    }

    [AllowAnonymous]
    [HttpGet("wopi/files/{id:guid}")]
    public async Task<IActionResult> CheckFileInfo(Guid id, [FromQuery(Name = "access_token")] string? token, CancellationToken ct)
    {
        var file = await ReadDocument(id, WopiToken(token), ct);
        if (file is null) return NotFound();
        return new JsonResult(new
        {
            BaseFileName = file.FileName, OwnerId = file.UserId, UserId = file.UserId, Size = file.Bytes.Length,
            Version = id.ToString("N"), UserFriendlyName = "Viewer", UserCanWrite = false, ReadOnly = true, SupportsLocks = false
        }, new System.Text.Json.JsonSerializerOptions());
    }

    [AllowAnonymous]
    [HttpGet("wopi/files/{id:guid}/contents")]
    public async Task<IActionResult> GetFile(Guid id, [FromQuery(Name = "access_token")] string? token, CancellationToken ct)
    {
        var file = await ReadDocument(id, WopiToken(token), ct);
        if (file is null) return NotFound();
        if (long.TryParse(Request.Headers["X-WOPI-MaxExpectedSize"], out var maxSize) && file.Bytes.LongLength > maxSize)
            return StatusCode(412);
        Response.Headers["X-WOPI-ItemVersion"] = id.ToString("N");
        return DocumentResult(file);
    }

    private async Task<FilePreviewSetting> ReadSettings(CancellationToken ct) =>
        await db.FilePreviewSettings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == SettingsId, ct) ?? new FilePreviewSetting();

    private async Task<PreviewDocument?> ReadDocument(Guid id, string? token, CancellationToken ct)
    {
        var file = sessions.Find(id, token);
        return file is not null && (await ReadSettings(ct)).Enabled ? file : null;
    }

    private string? WopiToken(string? token) =>
        token ?? (Request.Headers.Authorization.ToString() is var header && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header[7..] : null);

    private FileContentResult DocumentResult(PreviewDocument file)
    {
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Bytes, "application/octet-stream", file.FileName, enableRangeProcessing: true);
    }

    private static string KkFileViewEndpoint(string endpoint)
    {
        var uri = new Uri(endpoint);
        var path = uri.AbsolutePath.TrimEnd('/');
        var page = path[(path.LastIndexOf('/') + 1)..];
        if (page is "index" or "integrated")
            path = path[..^page.Length].TrimEnd('/');
        else if (path.Length > 0)
            return endpoint;

        return uri.GetLeftPart(UriPartial.Authority) + path + "/onlinePreview" + uri.Query;
    }

    private static bool ValidEndpoint(FilePreviewMode mode, string endpoint)
    {
        var expanded = endpoint.Replace("{ext}", "docx", StringComparison.Ordinal);
        if (mode == FilePreviewMode.CustomUrl)
        {
            if (!expanded.Contains("{url}", StringComparison.Ordinal)) return false;
            expanded = expanded.Replace("{url}", "https%3A%2F%2Fexample.com%2Ffile.docx", StringComparison.Ordinal)
                .Replace("{name}", "file.docx", StringComparison.Ordinal);
        }
        if (expanded.Contains('{') || expanded.Contains('}') || !TryHttps(expanded, out var uri)) return false;
        var query = QueryHelpers.ParseQuery(uri.Query);
        if (mode == FilePreviewMode.KkFileView && query.ContainsKey("url") ||
            mode == FilePreviewMode.Wopi && (query.ContainsKey("WOPISrc") || query.ContainsKey("access_token")))
            return false;
        // Substitutions belong to the request path or query, never the host.
        var authorityEnd = endpoint.IndexOfAny(['/', '?'], "https://".Length);
        return authorityEnd < 0 || !endpoint.AsSpan(0, authorityEnd).Contains('{');
    }

    private static bool TryHttps(string value, out Uri uri)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out uri!) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 && !string.IsNullOrWhiteSpace(uri.Host) &&
            !value.Contains('\\') && !value.Any(char.IsControl);
    }
}

public sealed record FilePreviewRequest(bool Enabled, FilePreviewMode Mode,
    [MaxLength(2048)] string? Endpoint, [MaxLength(512)] string? PublicBaseUrl);
