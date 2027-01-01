using Jiaowu.Api.Infrastructure.Localization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Infrastructure.Pdf;
using SkiaSharp;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Jiaowu.Api.Infrastructure.Grades;

public static partial class GradeAnalysisWordReportGenerator
{
    private static W.Table MetadataTable(IEnumerable<(string Label, string Value)> items)
    {
        var rows = items.Select(x => new[] { x.Label, x.Value });
        return DataTable([SharedResourceText.Get("GradeReports.Column.Item"), SharedResourceText.Get("GradeReports.Column.Details")], rows, [1800, 7560], false);
    }

    private static W.Table MetricsTable(TeachingClassMetrics value)
    {
        return DataTable(
            [SharedResourceText.Get("GradeReports.Column.Metric"), SharedResourceText.Get("GradeReports.Column.Result"), SharedResourceText.Get("GradeReports.Column.Metric"), SharedResourceText.Get("GradeReports.Column.Result")],
            [
                [SharedResourceText.Get("GradeReports.Column.Maximum"), Score(value.HighestScore), SharedResourceText.Get("GradeReports.Column.Minimum"), Score(value.LowestScore)],
                [SharedResourceText.Get("GradeReports.Column.Average"), Score(value.AverageScore), SharedResourceText.Get("GradeReports.Column.Median"), Score(value.MedianScore)],
                [SharedResourceText.Get("GradeReports.Column.PassedCount"), SharedResourceText.Get("GradeReports.Value.Students", value.PassedCount), SharedResourceText.Get("GradeReports.Column.PassRate"), Rate(value.PassRate)],
                [SharedResourceText.Get("GradeReports.Column.ExcellentCount"), SharedResourceText.Get("GradeReports.Value.Students", value.ExcellentCount), SharedResourceText.Get("GradeReports.Column.ExcellentRate"), Rate(value.ExcellentRate)],
                [SharedResourceText.Get("GradeReports.Column.StandardDeviation"), value.StandardDeviation.ToString("0.00"), SharedResourceText.Get("GradeReports.Column.ValidCount"), SharedResourceText.Get("GradeReports.Value.Grades", value.StudentCount)]
            ],
            [1800, 2880, 1800, 2880]);
    }

    private static W.Table DataTable(
        IReadOnlyList<string> headers,
        IEnumerable<string[]> rows,
        IReadOnlyList<int> widths,
        bool shadeHeader = true)
    {
        var table = new W.Table();
        table.Append(new TableProperties(
            new TableWidth { Width = ContentWidth.ToString(), Type = TableWidthUnitValues.Dxa },
            new TableIndentation { Width = 120, Type = TableWidthUnitValues.Dxa },
            new TableLayout { Type = TableLayoutValues.Fixed },
            new TableBorders(
                Border<TopBorder>(), Border<LeftBorder>(), Border<BottomBorder>(),
                Border<RightBorder>(), Border<InsideHorizontalBorder>(), Border<InsideVerticalBorder>()),
            new TableCellMarginDefault(
                new TopMargin { Width = "80", Type = TableWidthUnitValues.Dxa },
                new TableCellLeftMargin { Width = 120, Type = TableWidthValues.Dxa },
                new BottomMargin { Width = "80", Type = TableWidthUnitValues.Dxa },
                new TableCellRightMargin { Width = 120, Type = TableWidthValues.Dxa })));
        table.Append(new TableGrid(widths.Select(x => new GridColumn { Width = x.ToString() })));
        table.Append(Row(headers, widths, shadeHeader ? LightFill : "FFFFFF", true, true));
        foreach (var row in rows)
            table.Append(Row(row, widths, "FFFFFF", false, false));
        return table;
    }

    private static TableRow Row(
        IReadOnlyList<string> values,
        IReadOnlyList<int> widths,
        string fill,
        bool bold,
        bool repeat)
    {
        var row = new TableRow();
        if (repeat) row.AppendChild(new TableRowProperties(new TableHeader()));
        for (var i = 0; i < widths.Count; i++)
        {
            var cell = new TableCell();
            cell.Append(new TableCellProperties(
                new TableCellWidth { Width = widths[i].ToString(), Type = TableWidthUnitValues.Dxa },
                new Shading { Fill = fill, Val = ShadingPatternValues.Clear }));
            var lines = (i < values.Count ? values[i] : "").Split('\n');
            foreach (var line in lines)
                cell.Append(Paragraph(line, 19, bold, Ink, 0, 0));
            row.Append(cell);
        }
        return row;
    }

    private static T Border<T>() where T : BorderType, new() =>
        new() { Val = BorderValues.Single, Color = "D6DBE1", Size = 4 };

    private static W.Table Callout(string text)
    {
        return DataTable([SharedResourceText.Get("GradeReports.Column.MainFindings")], [[text]], [ContentWidth]);
    }

    private static Paragraph Heading(string text, int level)
    {
        var paragraph = new Paragraph(new ParagraphProperties(new ParagraphStyleId { Val = $"Heading{level}" }));
        paragraph.Append(Run(text, level == 1 ? 32 : 26, true, level == 1 ? Blue : DarkBlue));
        return paragraph;
    }

    private static Paragraph Paragraph(
        string text,
        int size,
        bool bold,
        string color,
        int before,
        int after)
    {
        var paragraph = new Paragraph(new ParagraphProperties(
            new SpacingBetweenLines { Before = before.ToString(), After = after.ToString(), Line = "264", LineRule = LineSpacingRuleValues.Auto }));
        paragraph.Append(Run(text, size, bold, color));
        return paragraph;
    }

    private static Run Run(string text, int size, bool bold, string color)
    {
        return new Run(
            new RunProperties(
                new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", EastAsia = "Microsoft YaHei" },
                new Bold { Val = bold },
                new Color { Val = color },
                new FontSize { Val = size.ToString() },
                new FontSizeComplexScript { Val = size.ToString() }),
            new Text(text) { Space = SpaceProcessingModeValues.Preserve });
    }

    private static Paragraph ImageParagraph(
        MainDocumentPart mainPart,
        byte[] image,
        string description,
        double widthInches,
        double heightInches)
    {
        var part = mainPart.AddImagePart(ImagePartType.Png);
        using (var stream = new MemoryStream(image)) part.FeedData(stream);
        var relationshipId = mainPart.GetIdOfPart(part);
        var width = (long)(widthInches * 914400L);
        var height = (long)(heightInches * 914400L);
        var drawing = new W.Drawing(
            new DW.Inline(
                new DW.Extent { Cx = width, Cy = height },
                new DW.EffectExtent { LeftEdge = 0, TopEdge = 0, RightEdge = 0, BottomEdge = 0 },
                new DW.DocProperties { Id = (UInt32Value)(uint)(mainPart.ImageParts.Count()), Name = description, Description = description },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(new A.GraphicData(
                    new PIC.Picture(
                        new PIC.NonVisualPictureProperties(
                            new PIC.NonVisualDrawingProperties { Id = 0, Name = description, Description = description },
                            new PIC.NonVisualPictureDrawingProperties()),
                        new PIC.BlipFill(
                            new A.Blip { Embed = relationshipId, CompressionState = A.BlipCompressionValues.Print },
                            new A.Stretch(new A.FillRectangle())),
                        new PIC.ShapeProperties(
                            new A.Transform2D(
                                new A.Offset { X = 0, Y = 0 },
                                new A.Extents { Cx = width, Cy = height }),
                            new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
            { DistanceFromTop = 0, DistanceFromBottom = 0, DistanceFromLeft = 0, DistanceFromRight = 0 });
        var paragraph = new Paragraph(new ParagraphProperties(
            new Justification { Val = JustificationValues.Center },
            new SpacingBetweenLines { Before = "0", After = "120" }));
        paragraph.Append(new Run(drawing));
        return paragraph;
    }

    private static void AddStyles(MainDocumentPart mainPart)
    {
        var stylesPart = mainPart.AddNewPart<StyleDefinitionsPart>();
        var normal = new Style(
            new StyleName { Val = "Normal" },
            new StyleRunProperties(
                new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", EastAsia = "Microsoft YaHei" },
                new FontSize { Val = "22" }, new Color { Val = Ink }),
            new StyleParagraphProperties(
                new SpacingBetweenLines { Before = "0", After = "120", Line = "264", LineRule = LineSpacingRuleValues.Auto }))
        { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true };
        var h1 = new Style(
            new StyleName { Val = "heading 1" },
            new BasedOn { Val = "Normal" },
            new NextParagraphStyle { Val = "Normal" },
            new StyleRunProperties(new RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", EastAsia = "Microsoft YaHei" }, new Bold(), new Color { Val = Blue }, new FontSize { Val = "32" }),
            new StyleParagraphProperties(new KeepNext(), new SpacingBetweenLines { Before = "320", After = "160" }))
        { Type = StyleValues.Paragraph, StyleId = "Heading1" };
        stylesPart.Styles = new Styles(normal, h1);
        stylesPart.Styles.Save();
    }

    private static HeaderFooterIds AddHeaderAndFooter(MainDocumentPart mainPart, string productName)
    {
        var defaultHeader = mainPart.AddNewPart<HeaderPart>();
        defaultHeader.Header = CreateHeader(productName);
        defaultHeader.Header.Save();
        var evenHeader = mainPart.AddNewPart<HeaderPart>();
        evenHeader.Header = CreateHeader(productName);
        evenHeader.Header.Save();
        var defaultFooter = mainPart.AddNewPart<FooterPart>();
        defaultFooter.Footer = CreateFooter();
        defaultFooter.Footer.Save();
        var evenFooter = mainPart.AddNewPart<FooterPart>();
        evenFooter.Footer = CreateFooter();
        evenFooter.Footer.Save();
        return new HeaderFooterIds(
            mainPart.GetIdOfPart(defaultHeader),
            mainPart.GetIdOfPart(evenHeader),
            mainPart.GetIdOfPart(defaultFooter),
            mainPart.GetIdOfPart(evenFooter));
    }

    private static Header CreateHeader(string productName) =>
        new(Paragraph(SharedResourceText.Get("GradeReports.Header", productName), 18, false, Muted, 0, 0));

    private static Footer CreateFooter()
    {
        var footerParagraph = new Paragraph(new ParagraphProperties(new Justification { Val = JustificationValues.Right }));
        var pageLabel = SharedResourceText.Get("GradeReports.Footer.Page").Split("{0}", 2);
        footerParagraph.Append(Run(pageLabel[0], 18, false, Muted));
        footerParagraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.Begin }));
        footerParagraph.Append(new Run(new FieldCode(" PAGE ")));
        footerParagraph.Append(new Run(new FieldChar { FieldCharType = FieldCharValues.End }));
        if (pageLabel.Length == 2 && pageLabel[1].Length > 0)
            footerParagraph.Append(Run(pageLabel[1], 18, false, Muted));
        return new Footer(footerParagraph);
    }

    private sealed record HeaderFooterIds(
        string DefaultHeader,
        string EvenHeader,
        string DefaultFooter,
        string EvenFooter);
}
