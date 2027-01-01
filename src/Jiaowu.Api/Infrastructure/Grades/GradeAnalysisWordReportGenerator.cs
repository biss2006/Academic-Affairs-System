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
    private const string Blue = "2E74B5";
    private const string DarkBlue = "1F4D78";
    private const string Ink = "263238";
    private const string Muted = "68707A";
    private const string LightFill = "F2F4F7";
    private const int ContentWidth = 9360;

    public static byte[] Generate(
        TeachingClassAnalysisReport report,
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
        CourseOverallAnalysisReport report,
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

    private static string Score(decimal value) => value.ToString("0.0");
    private static string Rate(decimal value) => $"{value:0.0}%";
    private static string Percent(int value, int total) => total == 0 ? "0.0%" : $"{(decimal)value / total * 100m:0.0}%";
}
