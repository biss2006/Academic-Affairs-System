using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Operations.Contracts;

namespace Jiaowu.Api.Modules.Operations.Application.Commands;

internal sealed class FilePreviewCommands(AppDbContext db)
{
    internal static readonly Guid SettingsId = new("c0a34392-5002-4439-9e71-786249579aba");

    public async Task<string?> SaveAsync(FilePreviewRequest request, CancellationToken ct)
    {
        var endpoint = request.Endpoint?.Trim() ?? "";
        var publicBaseUrl = request.PublicBaseUrl?.Trim().TrimEnd('/') ?? "";
        if (!Enum.IsDefined(request.Mode) ||
            (request.Enabled && (!TryHttps(publicBaseUrl, out var baseUri) || baseUri.Query.Length != 0 ||
                !ValidEndpoint(request.Mode, endpoint))))
            return SharedResourceText.Get("FilePreview.Messages.InvalidServiceConfiguration", "{url}");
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
        return null;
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
