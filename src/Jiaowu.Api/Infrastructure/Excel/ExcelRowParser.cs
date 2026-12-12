using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Infrastructure.Excel;

public static class ExcelRowParser
{
    public static string? Required(ExcelRow row, string header, List<string> errors)
    {
        var value = Optional(row, header);
        if (value is not null) return value;
        errors.Add(SharedResourceText.Get("ExcelImport.Row.Required", row.RowNumber, header));
        return null;
    }

    public static string? Optional(ExcelRow row, string header) =>
        string.IsNullOrWhiteSpace(row[header]) ? null : row[header].Trim();

    public static int? ParseInt(
        ExcelRow row, string header, int minimum, int maximum, List<string> errors)
    {
        if (int.TryParse(row[header], out var value) && value >= minimum && value <= maximum)
            return value;
        errors.Add(SharedResourceText.Get("ExcelImport.Row.IntegerRange", row.RowNumber, header, minimum, maximum));
        return null;
    }

    public static DateOnly? ParseDate(
        ExcelRow row, string header, bool required, List<string> errors)
    {
        var text = row[header];
        if (string.IsNullOrWhiteSpace(text) && !required) return null;
        if (DateOnly.TryParse(text, out var value)) return value;
        errors.Add(SharedResourceText.Get("ExcelImport.Row.ValidDateRequired", row.RowNumber, header));
        return null;
    }

}
