namespace Jiaowu.Api.Infrastructure.Excel;

internal static class StatisticsWorkbook
{
    internal static byte[] Create(Dictionary<string, IEnumerable<object?[]>> sheets)
    {
        // MultiSheet export: use ClosedXML directly
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        foreach (var (sheetName, rows) in sheets)
        {
            var sheet = workbook.Worksheets.Add(sheetName);
            var rowList = rows.ToList();
            if (rowList.Count > 0 && rowList[0].Length > 0)
            {
                // Write rows
                for (int r = 0; r < rowList.Count; r++)
                {
                    for (int c = 0; c < rowList[r].Length; c++)
                    {
                        var cell = sheet.Cell(r + 1, c + 1);
                        var val = rowList[r][c];
                        if (val is double d)
                            cell.Value = d;
                        else if (val is int i)
                            cell.Value = i;
                        else if (val is decimal m)
                            cell.Value = (double)m;
                        else
                            cell.SetValue(val?.ToString() ?? "");
                    }
                }
                // bold header row
                sheet.Row(1).Style.Font.Bold = true;
                sheet.Row(1).Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#1F3A6D");
                sheet.Row(1).Style.Font.FontColor = ClosedXML.Excel.XLColor.White;
                sheet.SheetView.FreezeRows(1);
                sheet.Columns().AdjustToContents(10, 38);
                sheet.RangeUsed()?.SetAutoFilter();
            }
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
