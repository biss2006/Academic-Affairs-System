using Jiaowu.Api.Infrastructure.Localization;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Infrastructure.Excel;

public static class TabularExport
{
    public static string[] LocalizeHeaders(params string[] keys) =>
        keys.Select(key => SharedResourceText.Get($"Exports.Columns.{key}")).ToArray();

    public static string[] DefaultHeaders(params string[] keys) =>
        keys.Select(key => SharedResourceText.GetDefault($"Exports.Columns.{key}")).ToArray();

    public static ActionResult Create(ControllerBase controller, string title, string[] headers,
        IReadOnlyList<IReadOnlyList<object?>> rows, string? columns, string? format)
    {
        int[] indices;
        if (columns is null) indices = Enumerable.Range(0, headers.Length).ToArray();
        else
        {
            var parts = columns.Split(',');
            if (parts.Any(part => !int.TryParse(part, out var index) || index < 0 || index >= headers.Length))
                return controller.BadRequest(new { message = SharedResourceText.Get("TabularExport.Messages.InvalidColumns") });
            indices = parts.Select(int.Parse).ToArray();
            if (indices.Distinct().Count() != indices.Length) return controller.BadRequest(new { message = SharedResourceText.Get("TabularExport.Messages.DuplicateColumns") });
        }
        var selectedHeaders = indices.Select(index => headers[index]).ToArray();
        var selectedRows = rows.Select(row => (IReadOnlyList<object?>)indices.Select(index => index < row.Count ? row[index] : null).ToArray()).ToArray();
        format = (format ?? "xlsx").ToLowerInvariant();
        try
        {
            var (bytes, contentType) = format switch
            {
                "xlsx" => (ExcelWorkbookHelper.Create(title, selectedHeaders, selectedRows), ExcelWorkbookHelper.ContentType),
                "txt" => (CreateText(selectedHeaders, selectedRows), "text/plain; charset=utf-8"),
                "dbf" => (CreateDbf(selectedRows, selectedHeaders.Length), "application/octet-stream"),
                _ => throw new InvalidDataException(SharedResourceText.Get("TabularExport.Messages.UnsupportedFormat"))
            };
            return controller.File(bytes, contentType, Jiaowu.Api.Infrastructure.Files.DownloadFileName.Export(title, "." + format));
        }
        catch (InvalidDataException ex) { return controller.BadRequest(new { message = ex.Message }); }
    }

    private static string Text(object? value) => value switch
    {
        null => "",
        DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable valueFormattable => valueFormattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
        _ => value.ToString() ?? ""
    };

    private static byte[] CreateText(string[] headers, IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var lines = new[] { string.Join("\t", headers.Select(Quote)) }
            .Concat(rows.Select(row => string.Join("\t", row.Select(value => Quote(Text(value))))));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(string.Join("\r\n", lines) + "\r\n")).ToArray();
    }

    private static byte[] CreateDbf(IReadOnlyList<IReadOnlyList<object?>> rows, int count)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var encoding = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var values = new List<byte[][]>(rows.Count);
        var widths = Enumerable.Repeat(1, count).ToArray();
        try
        {
            foreach (var row in rows)
            {
                var cells = row.Select(value => encoding.GetBytes(Text(value))).ToArray();
                for (var i = 0; i < count; i++) widths[i] = Math.Max(widths[i], cells[i].Length);
                values.Add(cells);
            }
        }
        catch (EncoderFallbackException) { throw new InvalidDataException(SharedResourceText.Get("TabularExport.Messages.DbfUnsupportedCharacters")); }
        if (widths.Any(width => width > 254) || widths.Sum() + 1 > ushort.MaxValue || 33 + count * 32 > ushort.MaxValue)
            throw new InvalidDataException(SharedResourceText.Get("TabularExport.Messages.DbfRecordTooLarge"));
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var today = DateTime.Today;
        writer.Write((byte)3); writer.Write((byte)(today.Year - 1900)); writer.Write((byte)today.Month); writer.Write((byte)today.Day);
        writer.Write(rows.Count); writer.Write((ushort)(33 + count * 32)); writer.Write((ushort)(1 + widths.Sum()));
        writer.Write(new byte[17]); writer.Write((byte)0x7A); writer.Write(new byte[2]);
        for (var i = 0; i < count; i++)
        {
            var name = Encoding.ASCII.GetBytes($"F{i + 1:D3}");
            writer.Write(name); writer.Write(new byte[11 - name.Length]); writer.Write((byte)'C'); writer.Write(new byte[4]);
            writer.Write((byte)widths[i]); writer.Write((byte)0); writer.Write(new byte[14]);
        }
        writer.Write((byte)0x0D);
        foreach (var row in values)
        {
            writer.Write((byte)' ');
            for (var i = 0; i < count; i++) { writer.Write(row[i]); writer.Write(Enumerable.Repeat((byte)' ', widths[i] - row[i].Length).ToArray()); }
        }
        writer.Write((byte)0x1A);
        return stream.ToArray();
    }
}

