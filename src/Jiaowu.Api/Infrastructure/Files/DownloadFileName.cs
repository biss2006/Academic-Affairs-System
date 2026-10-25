namespace Jiaowu.Api.Infrastructure.Files;

/// <summary>
/// Creates predictable, Windows-safe names for files the browser downloads.
/// </summary>
public static class DownloadFileName
{
    // Do not use Path.GetInvalidFileNameChars(): its result is platform-specific,
    // while downloaded names must remain usable on Windows regardless of where
    // the API is built or hosted.
    private static readonly char[] WindowsInvalidFileNameChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    public static string Export(string title, string extension, params string?[] parts) =>
        Build(title, extension, includeTimestamp: true, parts);

    public static string Template(string title, string extension, params string?[] parts) =>
        Build(title, extension, includeTimestamp: false, [.. parts, "导入模板"]);

    public static string Document(string title, string extension, params string?[] parts) =>
        Build(title, extension, includeTimestamp: false, parts);

    private static string Build(
        string title,
        string extension,
        bool includeTimestamp,
        IReadOnlyCollection<string?> parts)
    {
        var segments = new List<string> { Clean(title) };
        segments.AddRange(parts.Select(Clean).Where(value => value.Length > 0));
        var uniqueSuffix = includeTimestamp
            ? $"{DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)):yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}"[..26].ToUpperInvariant()
            : null;
        var name = string.Join('-', segments.Where(value => value.Length > 0));
        var suffixLength = uniqueSuffix is null ? 0 : uniqueSuffix.Length + 1;
        var maximumBaseLength = Math.Max(1, 180 - suffixLength);
        if (name.Length > maximumBaseLength) name = name[..maximumBaseLength].TrimEnd('.', ' ', '-');
        if (uniqueSuffix is not null) name = $"{name}-{uniqueSuffix}";
        return $"{name}{NormalizeExtension(extension)}";
    }

    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var cleaned = new string(value.Trim().Select(character =>
            WindowsInvalidFileNameChars.Contains(character) || char.IsControl(character) ? '-' : character).ToArray());
        return cleaned.Trim('.', ' ');
    }

    private static string NormalizeExtension(string extension) =>
        extension.StartsWith('.') ? extension : $".{extension}";
}
