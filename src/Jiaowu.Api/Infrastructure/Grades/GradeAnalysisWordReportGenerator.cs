using Jiaowu.Api.Infrastructure.Localization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Infrastructure.Pdf;
using SkiaSharp;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Jiaowu.Api.Infrastructure.Grades;

public static class GradeAnalysisWordReportGenerator
{
    private const string Blue = "2E74B5";
    private const string DarkBlue = "1F4D78";
    private const string Ink = "263238";
    private const string Muted = "68707A";
    private const string LightFill = "F2F4F7";
    private const int ContentWidth = 9360;

    public static byte[] Generate(
        GradeAnalyticsController.TeachingClassAnalysisReport report,
        DateTime generatedAt,
        string productName,
        string? chineseFontPath = null)
    {
        ArgumentNullException.ThrowIfNull(report.Summary);
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
        {
            document.PackageProperties.Title = SharedResourceText.Get("GradeReports.Title.ClassWithCourse", report.CourseName);
            document.PackageProperties.Subject = SharedResourceText.Get("GradeReports.Title.ClassSubject");
            document.PackageProperties.Creator = productName;
            document.PackageProperties.Created = generatedAt;

            var mainPart = document.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var settingsPart = mainPart.AddNewPart<DocumentSettingsPart>();
            settingsPart.Settings = new Settings(new EvenAndOddHeaders());
            settingsPart.Settings.Save();
            AddStyles(mainPart);
            var headerFooterIds = AddHeaderAndFooter(mainPart, productName);
            BuildBody(mainPart, report, generatedAt, headerFooterIds, chineseFontPath);
            mainPart.Document.Save();
        }
        return stream.ToArray();
    }

    public static byte[] Generate(
        GradeAnalyticsController.CourseOverallAnalysisReport report,
        DateTime generatedAt,
        string productName,
        string? chineseFontPath = null)
    {
        ArgumentNullException.ThrowIfNull(report.Summary);
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
        {
            document.PackageProperties.Title = SharedResourceText.Get("GradeReports.Title.CourseWithCourse", report.Summary.CourseName);
            document.PackageProperties.Subject = SharedResourceText.Get("GradeReports.Title.CourseSubject");
            document.PackageProperties.Creator = productName;
            document.PackageProperties.Created = generatedAt;

            var mainPart = document.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var settingsPart = mainPart.AddNewPart<DocumentSettingsPart>();
            settingsPart.Settings = new Settings(new EvenAndOddHeaders());
            settingsPart.Settings.Save();
            AddStyles(mainPart);
            var headerFooterIds = AddHeaderAndFooter(mainPart, productName);
            BuildCourseOverallBody(mainPart, report, generatedAt, headerFooterIds, chineseFontPath);
            mainPart.Document.Save();
        }
        return stream.ToArray();
    }

    private static void BuildBody(
        MainDocumentPart mainPart,
        GradeAnalyticsController.TeachingClassAnalysisReport report,
        DateTime generatedAt,
        HeaderFooterIds headerFooterIds,
        string? chineseFontPath)
    {
        var body = mainPart.Document?.Body
            ?? throw new InvalidOperationException("The report document body has not been initialized.");
        var summary = report.Summary!;

        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Title.Class"), 46, true, "000000", 0, 80));
        body.Append(Paragraph($"{report.CourseName} · {report.TaskName}", 28, false, Muted, 0, 220));
        var metadata = new List<(string Label, string Value)>
        {
            (SharedResourceText.Get("GradeReports.Column.Course"), $"{report.CourseCode}  {report.CourseName}"),
            (SharedResourceText.Get("GradeReports.Column.TeachingClass"), $"{report.TaskNumber}  {report.TaskName}"),
            (SharedResourceText.Get("GradeReports.Column.Term"), report.TermName),
            (SharedResourceText.Get("GradeReports.Column.GeneratedAt"), generatedAt.ToString("yyyy-MM-dd HH:mm")),
            (SharedResourceText.Get("GradeReports.Column.UpdatedAt"), summary.CalculatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")),
            (SharedResourceText.Get("GradeReports.Column.Population"), SharedResourceText.Get("GradeReports.Value.PublishedGrades", summary.StudentCount))
        };
        var administrativeClasses = report.PeerTeachingClasses
            .FirstOrDefault(x => x.IsSelected)?.ClassNames;
        if (!string.IsNullOrWhiteSpace(administrativeClasses))
            metadata.Insert(2, (SharedResourceText.Get("GradeReports.Column.AdministrativeClasses"), administrativeClasses));
        body.Append(MetadataTable(metadata));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.Summary"), 1));
        body.Append(Callout(BuildExecutiveSummary(report)));
        body.Append(MetricsTable(summary));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.ScoreDistribution"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Chart.ClassScoreBandsCaption"), 20, false, Muted, 80, 80));
        body.Append(ImageParagraph(mainPart, DrawScoreBands(summary.ScoreBands, chineseFontPath), SharedResourceText.Get("GradeReports.Chart.ScoreBands"), 6.3, 3.0));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.ScoreBand"), SharedResourceText.Get("GradeReports.Column.LowerBound"), SharedResourceText.Get("GradeReports.Column.UpperBound"), SharedResourceText.Get("GradeReports.Column.Count"), SharedResourceText.Get("GradeReports.Column.Share")],
            summary.ScoreBands.Select(x => new[]
            {
                x.Label,
                x.LowerBound.ToString("0.#"),
                x.UpperBound?.ToString("0.#") ?? SharedResourceText.Get("GradeReports.Value.NoUpperBound"),
                x.StudentCount.ToString(),
                Percent(x.StudentCount, summary.StudentCount)
            }),
            [1800, 1500, 1500, 1500, 3060]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.PeerClasses"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Chart.ClassAverageCaption"), 20, false, Muted, 80, 80));
        var peerChartHeight = Math.Clamp(1.45 + report.PeerTeachingClasses.Count * 0.32, 1.8, 3.35);
        body.Append(ImageParagraph(mainPart, DrawPeerAverages(report.PeerTeachingClasses, chineseFontPath), SharedResourceText.Get("GradeReports.Chart.ClassAverages"), 6.3, peerChartHeight));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.ClassAndTeacher"), SharedResourceText.Get("GradeReports.Column.Count"), SharedResourceText.Get("GradeReports.Column.Average"), SharedResourceText.Get("GradeReports.Column.Median"), SharedResourceText.Get("GradeReports.Column.StandardDeviation"), SharedResourceText.Get("GradeReports.Column.PassRate"), SharedResourceText.Get("GradeReports.Column.ExcellentRate")],
            report.PeerTeachingClasses.Select(x => new[]
            {
                $"{x.TaskNumber}{(x.IsSelected ? SharedResourceText.Get("GradeReports.Value.SelectedClass") : "")}\n{x.TeacherNames}",
                x.StudentCount.ToString(),
                Score(x.AverageScore),
                Score(x.MedianScore),
                x.StandardDeviation.ToString("0.00"),
                Rate(x.PassRate),
                Rate(x.ExcellentRate)
            }),
            [2600, 820, 1050, 1050, 1050, 1395, 1395]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.ScopeBenchmarks"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.ScopeBenchmarksExplanation"), 22, false, Muted, 0, 100));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.GroupType"), SharedResourceText.Get("GradeReports.Column.GroupName"), SharedResourceText.Get("GradeReports.Column.Count"), SharedResourceText.Get("GradeReports.Column.Maximum"), SharedResourceText.Get("GradeReports.Column.Average"), SharedResourceText.Get("GradeReports.Column.Minimum"), SharedResourceText.Get("GradeReports.Column.PassRate")],
            report.ScopeBenchmarks.Select(x => new[]
            {
                x.Scope, x.Name, x.StudentCount.ToString(), Score(x.HighestScore),
                Score(x.AverageScore), Score(x.LowestScore), Rate(x.PassRate)
            }),
            [980, 2200, 900, 1200, 1200, 1200, 1680]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.AnnualTrends"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Chart.HistoryCaption"), 20, false, Muted, 80, 80));
        body.Append(ImageParagraph(mainPart, DrawHistory(report.History, chineseFontPath), SharedResourceText.Get("GradeReports.Chart.History"), 6.3, 3.15));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.Term"), SharedResourceText.Get("GradeReports.Column.UniversityCount"), SharedResourceText.Get("GradeReports.Column.UniversityAverage"), SharedResourceText.Get("GradeReports.Column.UniversityPassRate"), SharedResourceText.Get("GradeReports.Column.TeacherCount"), SharedResourceText.Get("GradeReports.Column.TeacherAverage"), SharedResourceText.Get("GradeReports.Column.TeacherPassRate")],
            report.History.Select(x => new[]
            {
                x.TermName,
                x.CourseStudentCount.ToString(),
                Score(x.CourseAverageScore),
                Rate(x.CoursePassRate),
                x.Instructor?.StudentCount.ToString() ?? "—",
                x.Instructor is null ? "—" : Score(x.Instructor.AverageScore),
                x.Instructor is null ? "—" : Rate(x.Instructor.PassRate)
            }),
            [1700, 1050, 1200, 1450, 1050, 1200, 1710]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.Methodology"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.ClassPopulation"), 22, false, Ink, 0, 80));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.ClassMeasures"), 22, false, Ink, 0, 80));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.ClassComparisons"), 22, false, Ink, 0, 80));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.Use"), 22, false, Ink, 0, 80));

        body.Append(new SectionProperties(
            new HeaderReference { Type = HeaderFooterValues.Default, Id = headerFooterIds.DefaultHeader },
            new HeaderReference { Type = HeaderFooterValues.Even, Id = headerFooterIds.EvenHeader },
            new FooterReference { Type = HeaderFooterValues.Default, Id = headerFooterIds.DefaultFooter },
            new FooterReference { Type = HeaderFooterValues.Even, Id = headerFooterIds.EvenFooter },
            new PageSize { Width = 12240, Height = 15840 },
            new PageMargin { Top = 1440, Right = 1440, Bottom = 1440, Left = 1440, Header = 708, Footer = 708 }));
    }

    private static void BuildCourseOverallBody(
        MainDocumentPart mainPart,
        GradeAnalyticsController.CourseOverallAnalysisReport report,
        DateTime generatedAt,
        HeaderFooterIds headerFooterIds,
        string? chineseFontPath)
    {
        var body = mainPart.Document?.Body
            ?? throw new InvalidOperationException("The report document body has not been initialized.");
        var summary = report.Summary;

        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Title.Course"), 46, true, "000000", 0, 80));
        body.Append(Paragraph($"{summary.CourseName} · {summary.CollegeName}", 28, false, Muted, 0, 220));
        body.Append(MetadataTable([
            (SharedResourceText.Get("GradeReports.Column.Course"), $"{summary.CourseCode}  {summary.CourseName}"),
            (SharedResourceText.Get("GradeReports.Column.OfferingCollege"), summary.CollegeName),
            (SharedResourceText.Get("GradeReports.Column.Coverage"), SharedResourceText.Get("GradeReports.Value.Coverage", summary.TermCount, summary.TeachingClassCount)),
            (SharedResourceText.Get("GradeReports.Column.GeneratedAt"), generatedAt.ToString("yyyy-MM-dd HH:mm")),
            (SharedResourceText.Get("GradeReports.Column.UpdatedAt"), summary.CalculatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")),
            (SharedResourceText.Get("GradeReports.Column.Population"), SharedResourceText.Get("GradeReports.Value.PublishedGrades", summary.StudentCount))
        ]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.Summary"), 1));
        body.Append(Callout(BuildCourseExecutiveSummary(report)));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.Metric"), SharedResourceText.Get("GradeReports.Column.Result"), SharedResourceText.Get("GradeReports.Column.Metric"), SharedResourceText.Get("GradeReports.Column.Result")],
            [
                [SharedResourceText.Get("GradeReports.Column.Maximum"), Score(summary.HighestScore), SharedResourceText.Get("GradeReports.Column.Minimum"), Score(summary.LowestScore)],
                [SharedResourceText.Get("GradeReports.Column.Average"), Score(summary.AverageScore), SharedResourceText.Get("GradeReports.Column.PassRate"), Rate(summary.PassRate)],
                [SharedResourceText.Get("GradeReports.Column.PassedCount"), SharedResourceText.Get("GradeReports.Value.Students", summary.PassedCount), SharedResourceText.Get("GradeReports.Column.ExcellentRate"), Rate(summary.ExcellentRate)],
                [SharedResourceText.Get("GradeReports.Column.ExcellentCount"), SharedResourceText.Get("GradeReports.Value.Students", summary.ExcellentCount), SharedResourceText.Get("GradeReports.Column.TeachingClassCount"), SharedResourceText.Get("GradeReports.Value.Count", summary.TeachingClassCount)],
                [SharedResourceText.Get("GradeReports.Column.TermCount"), SharedResourceText.Get("GradeReports.Value.Count", summary.TermCount), SharedResourceText.Get("GradeReports.Column.ValidCount"), SharedResourceText.Get("GradeReports.Value.Grades", summary.StudentCount)]
            ],
            [1800, 2880, 1800, 2880]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.ScoreDistribution"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Chart.CourseScoreBandsCaption"), 20, false, Muted, 80, 80));
        body.Append(ImageParagraph(mainPart, DrawScoreBands(report.Distribution, chineseFontPath), SharedResourceText.Get("GradeReports.Chart.CourseScoreBands"), 6.3, 3.0));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.ScoreBand"), SharedResourceText.Get("GradeReports.Column.LowerBound"), SharedResourceText.Get("GradeReports.Column.UpperBound"), SharedResourceText.Get("GradeReports.Column.Count"), SharedResourceText.Get("GradeReports.Column.Share")],
            report.Distribution.Select(x => new[]
            {
                x.Label, x.LowerBound.ToString("0.#"), x.UpperBound?.ToString("0.#") ?? SharedResourceText.Get("GradeReports.Value.NoUpperBound"),
                x.StudentCount.ToString(), Percent(x.StudentCount, summary.StudentCount)
            }),
            [1800, 1500, 1500, 1500, 3060]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.TermTrends"), 1));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.Term"), SharedResourceText.Get("GradeReports.Column.TeachingClassCount"), SharedResourceText.Get("GradeReports.Column.Count"), SharedResourceText.Get("GradeReports.Column.Average"), SharedResourceText.Get("GradeReports.Column.PassRate"), SharedResourceText.Get("GradeReports.Column.ExcellentRate")],
            report.Terms.Select(x => new[]
            {
                x.TermName, x.TeachingClassCount.ToString(), x.StudentCount.ToString(),
                Score(x.AverageScore), Rate(x.PassRate), Rate(x.ExcellentRate)
            }),
            [2460, 1200, 1050, 1500, 1575, 1575]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.CollegeComparisons"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.CollegeComparisonExplanation"), 22, false, Muted, 0, 100));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.StudentCollege"), SharedResourceText.Get("GradeReports.Column.Count"), SharedResourceText.Get("GradeReports.Column.Average"), SharedResourceText.Get("GradeReports.Column.PassRate"), SharedResourceText.Get("GradeReports.Column.ExcellentRate")],
            report.StudentOrigins.Select(x => new[]
            {
                x.CollegeName, x.StudentCount.ToString(), Score(x.AverageScore),
                Rate(x.PassRate), Rate(x.ExcellentRate)
            }),
            [3600, 1200, 1500, 1530, 1530]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.ClassComparisons"), 1));
        body.Append(DataTable(
            [SharedResourceText.Get("GradeReports.Column.TermAndClass"), SharedResourceText.Get("GradeReports.Column.Instructor"), SharedResourceText.Get("GradeReports.Column.Count"), SharedResourceText.Get("GradeReports.Column.Average"), SharedResourceText.Get("GradeReports.Column.Median"), SharedResourceText.Get("GradeReports.Column.StandardDeviation"), SharedResourceText.Get("GradeReports.Column.PassRate"), SharedResourceText.Get("GradeReports.Column.ExcellentRate")],
            report.TeachingClasses.Select(x => new[]
            {
                $"{x.TermName}\n{x.TaskNumber}  {x.TaskName}", x.TeacherNames, x.StudentCount.ToString(),
                Score(x.AverageScore), Score(x.MedianScore), x.StandardDeviation.ToString("0.00"),
                Rate(x.PassRate), Rate(x.ExcellentRate)
            }),
            [2150, 1450, 720, 950, 950, 950, 1095, 1095]));

        body.Append(Heading(SharedResourceText.Get("GradeReports.Section.Methodology"), 1));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.CoursePopulation"), 22, false, Ink, 0, 80));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.CourseMeasures"), 22, false, Ink, 0, 80));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.CourseComparisons"), 22, false, Ink, 0, 80));
        body.Append(Paragraph(SharedResourceText.Get("GradeReports.Methodology.Use"), 22, false, Ink, 0, 80));

        body.Append(new SectionProperties(
            new HeaderReference { Type = HeaderFooterValues.Default, Id = headerFooterIds.DefaultHeader },
            new HeaderReference { Type = HeaderFooterValues.Even, Id = headerFooterIds.EvenHeader },
            new FooterReference { Type = HeaderFooterValues.Default, Id = headerFooterIds.DefaultFooter },
            new FooterReference { Type = HeaderFooterValues.Even, Id = headerFooterIds.EvenFooter },
            new PageSize { Width = 12240, Height = 15840 },
            new PageMargin { Top = 1440, Right = 1440, Bottom = 1440, Left = 1440, Header = 708, Footer = 708 }));
    }

    private static string BuildExecutiveSummary(GradeAnalyticsController.TeachingClassAnalysisReport report)
    {
        var summary = report.Summary!;
        var band = summary.ScoreBands.OrderByDescending(x => x.StudentCount).FirstOrDefault();
        var parts = new List<string>
        {
            SharedResourceText.Get("GradeReports.Summary.Class", summary.StudentCount, Score(summary.AverageScore), Score(summary.MedianScore), Rate(summary.PassRate), Rate(summary.ExcellentRate))
        };
        if (band is not null)
            parts.Add(SharedResourceText.Get("GradeReports.Summary.PopularBand", band.Label, band.StudentCount, Percent(band.StudentCount, summary.StudentCount)));
        if (report.UniversityDelta is { } delta)
            parts.Add(SharedResourceText.Get("GradeReports.Summary.ClassComparison", Direction(delta.AverageScoreDifference, SharedResourceText.Get("GradeReports.Value.Points")), Direction(delta.PassRateDifference, SharedResourceText.Get("GradeReports.Value.PercentagePoints"))));
        parts.Add(SharedResourceText.Get("GradeReports.Summary.ClassRange", summary.StandardDeviation, Score(summary.LowestScore), Score(summary.HighestScore)));
        return string.Concat(parts);
    }

    private static string BuildCourseExecutiveSummary(GradeAnalyticsController.CourseOverallAnalysisReport report)
    {
        var summary = report.Summary;
        var mainBand = report.Distribution.OrderByDescending(x => x.StudentCount).FirstOrDefault();
        var latestTerm = report.Terms.LastOrDefault();
        var parts = new List<string>
        {
            SharedResourceText.Get("GradeReports.Summary.Course", summary.StudentCount, summary.TermCount, summary.TeachingClassCount, Score(summary.AverageScore), Rate(summary.PassRate), Rate(summary.ExcellentRate))
        };
        if (mainBand is not null)
            parts.Add(SharedResourceText.Get("GradeReports.Summary.PopularBand", mainBand.Label, mainBand.StudentCount, Percent(mainBand.StudentCount, summary.StudentCount)));
        if (latestTerm is not null)
            parts.Add(SharedResourceText.Get("GradeReports.Summary.LatestTerm", latestTerm.TermName, Score(latestTerm.AverageScore), Rate(latestTerm.PassRate)));
        parts.Add(SharedResourceText.Get("GradeReports.Summary.CourseRange", Score(summary.LowestScore), Score(summary.HighestScore)));
        return string.Concat(parts);
    }

    private static string Direction(decimal value, string unit) =>
        value > 0 ? SharedResourceText.Get("GradeReports.Value.Higher", value, unit) : value < 0 ? SharedResourceText.Get("GradeReports.Value.Lower", Math.Abs(value), unit) : SharedResourceText.Get("GradeReports.Value.NoDifference");

    private static W.Table MetadataTable(IEnumerable<(string Label, string Value)> items)
    {
        var rows = items.Select(x => new[] { x.Label, x.Value });
        return DataTable([SharedResourceText.Get("GradeReports.Column.Item"), SharedResourceText.Get("GradeReports.Column.Details")], rows, [1800, 7560], false);
    }

    private static W.Table MetricsTable(GradeAnalyticsController.TeachingClassMetrics value)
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

    private static byte[] DrawScoreBands(
        IReadOnlyList<GradeAnalyticsController.ScoreBand> rows,
        string? chineseFontPath)
    {
        return DrawChart(1200, 540, (canvas, typeface) =>
        {
            DrawAxes(canvas, typeface, SharedResourceText.Get("GradeReports.Column.Count"), 70, 35, 1080, 430);
            var max = Math.Max(1, rows.Max(x => x.StudentCount));
            var barWidth = 150f;
            var gap = (1000f - rows.Count * barWidth) / Math.Max(1, rows.Count);
            for (var i = 0; i < rows.Count; i++)
            {
                var x = 105 + gap / 2 + i * (barWidth + gap);
                var height = rows[i].StudentCount / (float)max * 330;
                using var paint = new SKPaint { Color = new SKColor(46, 116, 181), IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(x, 430 - height, x + barWidth, 430), 8, 8, paint);
                DrawText(canvas, typeface, rows[i].StudentCount.ToString(), x + barWidth / 2, 415 - height, 24, Ink, SKTextAlign.Center, true);
                DrawText(canvas, typeface, rows[i].Label, x + barWidth / 2, 475, 18, Muted, SKTextAlign.Center);
            }
        }, chineseFontPath);
    }

    private static byte[] DrawPeerAverages(
        IReadOnlyList<GradeAnalyticsController.TeachingClassComparison> rows,
        string? chineseFontPath)
    {
        var visible = rows.Take(8).ToArray();
        var height = Math.Max(250, 120 + visible.Length * 62);
        return DrawChart(1200, height, (canvas, typeface) =>
        {
            var top = 55f;
            var rowHeight = 62f;
            DrawText(canvas, typeface, "0", 280, 40, 20, Muted, SKTextAlign.Center);
            DrawText(canvas, typeface, "50", 700, 40, 20, Muted, SKTextAlign.Center);
            DrawText(canvas, typeface, "100", 1120, 40, 20, Muted, SKTextAlign.Center);
            for (var i = 0; i < visible.Length; i++)
            {
                var y = top + i * rowHeight;
                var value = Math.Clamp((float)visible[i].AverageScore, 0, 100);
                DrawText(canvas, typeface, visible[i].TaskNumber, 245, y + 28, 21, visible[i].IsSelected ? Blue : Ink, SKTextAlign.Right, visible[i].IsSelected);
                using var track = new SKPaint { Color = new SKColor(235, 239, 244) };
                using var fill = new SKPaint { Color = visible[i].IsSelected ? new SKColor(46, 116, 181) : new SKColor(155, 177, 202) };
                canvas.DrawRoundRect(new SKRect(280, y, 1120, y + 34), 6, 6, track);
                canvas.DrawRoundRect(new SKRect(280, y, 280 + value / 100 * 840, y + 34), 6, 6, fill);
                DrawText(canvas, typeface, value.ToString("0.0"), 290 + value / 100 * 840, y + 27, 20, Ink, SKTextAlign.Left, true);
            }
        }, chineseFontPath);
    }

    private static byte[] DrawHistory(
        IReadOnlyList<GradeAnalyticsController.HistoricalComparison> rows,
        string? chineseFontPath)
    {
        return DrawChart(1200, 570, (canvas, typeface) =>
        {
            DrawAxes(canvas, typeface, SharedResourceText.Get("GradeReports.Column.Average"), 70, 35, 1080, 430);
            if (rows.Count == 0) return;
            var min = 0f;
            var max = 100f;
            var points = rows.Select((x, i) => new SKPoint(
                110 + (rows.Count == 1 ? 480 : i * 950f / (rows.Count - 1)),
                430 - ((float)x.CourseAverageScore - min) / (max - min) * 350)).ToArray();
            DrawLineSeries(canvas, typeface, points, rows.Select(x => x.CourseAverageScore).ToArray(), new SKColor(46, 116, 181));
            var teacher = rows.Select((x, i) => x.Instructor is null ? (SKPoint?)null : new SKPoint(
                110 + (rows.Count == 1 ? 480 : i * 950f / (rows.Count - 1)),
                430 - ((float)x.Instructor.AverageScore - min) / (max - min) * 350)).ToArray();
            DrawOptionalLineSeries(canvas, typeface, teacher, rows.Select(x => x.Instructor?.AverageScore).ToArray(), new SKColor(211, 133, 45));
            for (var i = 0; i < rows.Count; i++)
                DrawText(canvas, typeface, rows[i].TermName, points[i].X, 480, 20, Muted, SKTextAlign.Center);
            using var blue = new SKPaint { Color = new SKColor(46, 116, 181), StrokeWidth = 4 };
            using var gold = new SKPaint { Color = new SKColor(211, 133, 45), StrokeWidth = 4 };
            canvas.DrawLine(760, 520, 805, 520, blue);
            canvas.DrawLine(940, 520, 985, 520, gold);
            DrawText(canvas, typeface, SharedResourceText.Get("GradeReports.Chart.UniversitySeries"), 815, 528, 20, Ink);
            DrawText(canvas, typeface, SharedResourceText.Get("GradeReports.Chart.InstructorSeries"), 995, 528, 20, Ink);
        }, chineseFontPath);
    }

    private static byte[] DrawChart(
        int width,
        int height,
        Action<SKCanvas, SKTypeface> draw,
        string? chineseFontPath)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var typeface = PdfTypefaceResolver.ResolveChineseTypeface(chineseFontPath);
        draw(canvas, typeface);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 92);
        return data.ToArray();
    }

    private static void DrawAxes(SKCanvas canvas, SKTypeface typeface, string label, float left, float top, float right, float bottom)
    {
        using var axis = new SKPaint { Color = new SKColor(190, 198, 207), StrokeWidth = 2 };
        canvas.DrawLine(left, bottom, right, bottom, axis);
        canvas.DrawLine(left, top, left, bottom, axis);
        DrawText(canvas, typeface, label, left, 25, 21, Muted);
    }

    private static void DrawLineSeries(SKCanvas canvas, SKTypeface typeface, SKPoint[] points, decimal[] values, SKColor color)
    {
        using var paint = new SKPaint { Color = color, StrokeWidth = 4, IsAntialias = true, Style = SKPaintStyle.Stroke };
        using var fill = new SKPaint { Color = color, IsAntialias = true };
        using var builder = new SKPathBuilder();
        builder.MoveTo(points[0]);
        foreach (var point in points.Skip(1)) builder.LineTo(point);
        using var path = builder.Detach();
        canvas.DrawPath(path, paint);
        for (var i = 0; i < points.Length; i++)
        {
            canvas.DrawCircle(points[i], 7, fill);
            DrawText(canvas, typeface, values[i].ToString("0.0"), points[i].X, points[i].Y - 14, 19, Ink, SKTextAlign.Center, true);
        }
    }

    private static void DrawOptionalLineSeries(SKCanvas canvas, SKTypeface typeface, SKPoint?[] points, decimal?[] values, SKColor color)
    {
        var available = points.Select((point, index) => (point, index)).Where(x => x.point.HasValue).ToArray();
        if (available.Length == 0) return;
        using var paint = new SKPaint { Color = color, StrokeWidth = 4, IsAntialias = true, Style = SKPaintStyle.Stroke };
        using var fill = new SKPaint { Color = color, IsAntialias = true };
        for (var i = 1; i < available.Length; i++) canvas.DrawLine(available[i - 1].point!.Value, available[i].point!.Value, paint);
        foreach (var item in available)
        {
            var point = item.point!.Value;
            canvas.DrawCircle(point, 7, fill);
            DrawText(canvas, typeface, values[item.index]!.Value.ToString("0.0"), point.X, point.Y + 28, 19, Ink, SKTextAlign.Center, true);
        }
    }

    private static void DrawText(SKCanvas canvas, SKTypeface typeface, string text, float x, float y, float size, string color, SKTextAlign align = SKTextAlign.Left, bool bold = false)
    {
        using var font = new SKFont(typeface, size) { Embolden = bold };
        using var paint = new SKPaint { Color = SKColor.Parse(color), IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }

    private static string Score(decimal value) => value.ToString("0.0");
    private static string Rate(decimal value) => $"{value:0.0}%";
    private static string Percent(int value, int total) => total == 0 ? "0.0%" : $"{(decimal)value / total * 100m:0.0}%";

    private sealed record HeaderFooterIds(
        string DefaultHeader,
        string EvenHeader,
        string DefaultFooter,
        string EvenFooter);
}
