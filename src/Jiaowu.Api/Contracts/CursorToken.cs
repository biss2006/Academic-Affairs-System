using System.Text;
using System.Text.Json;

namespace Jiaowu.Api.Contracts;

/// <summary>Encodes endpoint-specific keyset values without exposing a query offset.</summary>
public static class CursorToken
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Encode<T>(T value) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Options)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool TryDecode<T>(string? token, out T? value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(token)) return true;
        try
        {
            var normalized = token.Replace('-', '+').Replace('_', '/');
            normalized = normalized.PadRight(normalized.Length + (4 - normalized.Length % 4) % 4, '=');
            value = JsonSerializer.Deserialize<T>(Encoding.UTF8.GetString(Convert.FromBase64String(normalized)), Options);
            return value is not null;
        }
        catch (JsonException) { return false; }
        catch (FormatException) { return false; }
    }
}
