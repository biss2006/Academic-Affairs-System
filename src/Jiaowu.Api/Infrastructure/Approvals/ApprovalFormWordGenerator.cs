using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Jiaowu.Api.Infrastructure.Approvals;

public static class ApprovalFormWordGenerator
{
    public static byte[] Generate(string institutionName, string title, IReadOnlyList<(string Label, string Value)> fields, DateTimeOffset downloadedAt)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
        {
            var main = document.AddMainDocumentPart();
            var footer = main.AddNewPart<FooterPart>();
            var beijingTime = downloadedAt.ToOffset(TimeSpan.FromHours(8));
            footer.Footer = new Footer(new Paragraph(
                new ParagraphProperties(new Justification { Val = JustificationValues.Right }),
                TextRun($"下载时间（北京时间）：{beijingTime:yyyy-MM-dd HH:mm:ss}", "宋体", "28")));
            footer.Footer.Save();
            var body = new Body();
            main.Document = new Document(body);
            body.Append(new Paragraph(new ParagraphProperties(new Justification { Val = JustificationValues.Center }),
                TextRun(institutionName, "方正小标宋简体", "44")));
            const string suffix = "申请表";
            var subject = title.EndsWith(suffix, StringComparison.Ordinal) ? title[..^suffix.Length] : title;
            body.Append(new Paragraph(new ParagraphProperties(new Justification { Val = JustificationValues.Center }),
                TextRun(subject, "宋体", "36"), TextRun(suffix, "黑体", "32")));
            var table = new Table(new TableProperties(
                new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
                new TableBorders(new TopBorder { Val = BorderValues.Single, Size = 6 },
                    new BottomBorder { Val = BorderValues.Single, Size = 6 },
                    new LeftBorder { Val = BorderValues.Single, Size = 6 },
                    new RightBorder { Val = BorderValues.Single, Size = 6 },
                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 6 },
                    new InsideVerticalBorder { Val = BorderValues.Single, Size = 6 })));
            table.Append(new TableGrid(new GridColumn { Width = "1500" }, new GridColumn { Width = "3000" },
                new GridColumn { Width = "1500" }, new GridColumn { Width = "3000" }));
            var pairs = new HashSet<(string, string)>
            {
                ("姓名", "学号"), ("课程编号", "学分"), ("学时", "授课教师"),
                ("教学班编号", "教学班名称")
            };
            for (var i = 0; i < fields.Count; i++)
            {
                var (label, value) = fields[i];
                if (i + 1 < fields.Count && pairs.Contains((label, fields[i + 1].Label)))
                {
                    var next = fields[++i];
                    table.Append(new TableRow(Cell(label, 1500), Cell(value, 3000),
                        Cell(next.Label, 1500), Cell(next.Value, 3000)));
                }
                else table.Append(new TableRow(Cell(label, 1500), Cell(value, 7500, 3)));
            }
            body.Append(table);
            body.Append(new SectionProperties(new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(footer) },
                new PageSize { Width = 11906, Height = 16838 },
                new PageMargin { Top = 1134, Bottom = 1134, Left = 1134, Right = 1134 }));
            main.Document.Save();
        }
        return stream.ToArray();
    }

    private static TableCell Cell(string value, int width, int span = 1) => new(
        new TableCellProperties(new TableCellWidth { Width = width.ToString(), Type = TableWidthUnitValues.Dxa },
            new GridSpan { Val = span }),
        new Paragraph(TextRun(value, "宋体", "28")));

    private static Run TextRun(string value, string chineseFont, string size) => new(
        new RunProperties(new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman",
                EastAsia = chineseFont, ComplexScript = "Times New Roman" },
            new FontSize { Val = size }, new FontSizeComplexScript { Val = size }),
        new Text(value) { Space = SpaceProcessingModeValues.Preserve });
}
