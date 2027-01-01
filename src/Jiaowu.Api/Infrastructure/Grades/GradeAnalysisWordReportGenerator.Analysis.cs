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
    private static void BuildBody(
        MainDocumentPart mainPart,
        TeachingClassAnalysisReport report,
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
        CourseOverallAnalysisReport report,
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

    private static string BuildExecutiveSummary(TeachingClassAnalysisReport report)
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

    private static string BuildCourseExecutiveSummary(CourseOverallAnalysisReport report)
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
}
