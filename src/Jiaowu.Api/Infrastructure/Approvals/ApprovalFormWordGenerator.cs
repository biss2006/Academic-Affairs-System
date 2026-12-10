using DocumentFormat.OpenXml;
using Jiaowu.Api.Infrastructure.Localization;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Jiaowu.Api.Infrastructure.Approvals;

public static class ApprovalFormWordGenerator
{
    private static readonly HashSet<string> CenteredValues = new(StringComparer.Ordinal)
    {
        "ApprovalForms.Fields.RequestId", "ApprovalForms.Fields.Name", "ApprovalForms.Fields.StudentNumber", "ApprovalForms.Fields.AdministrativeClass", "ApprovalForms.Fields.OriginalClass", "ApprovalForms.Fields.TargetClass", "ApprovalForms.Fields.StatusChangeType", "ApprovalForms.Fields.AffectedTerm",
        "ApprovalForms.Fields.Course", "ApprovalForms.Fields.CourseCode", "ApprovalForms.Fields.Credits", "ApprovalForms.Fields.Hours", "ApprovalForms.Fields.Teachers", "ApprovalForms.Fields.ClassCode", "ApprovalForms.Fields.ClassName", "ApprovalForms.Fields.TeachingTerm",
        "ApprovalForms.Fields.OriginalCourse", "ApprovalForms.Fields.SubstituteCourse", "ApprovalForms.Fields.LeaveType", "ApprovalForms.Fields.ReviewResult", "ApprovalForms.Fields.Reviewer", "ApprovalForms.Fields.SubmittedAt", "ApprovalForms.Fields.ReviewedAt",
        "ApprovalForms.Fields.StartUtc", "ApprovalForms.Fields.EndUtc", "ApprovalForms.Fields.SubmittedUtc", "ApprovalForms.Fields.ReviewedUtc", "ApprovalForms.Fields.ServiceStart", "ApprovalForms.Fields.DischargeDate",
        "ApprovalForms.Fields.RequestType", "ApprovalForms.Fields.OriginalBed", "ApprovalForms.Fields.PreferredBuilding", "ApprovalForms.Fields.PreferredRoom", "ApprovalForms.Fields.CurrentStatus", "ApprovalForms.Fields.AssignedBed",
        "ApprovalForms.Fields.AssessmentBatch", "ApprovalForms.Fields.AssessmentDimension", "ApprovalForms.Fields.ItemName", "ApprovalForms.Fields.ItemCategory", "ApprovalForms.Fields.ItemLevel", "ApprovalForms.Fields.OccurredOn", "ApprovalForms.Fields.ClaimedScore", "ApprovalForms.Fields.ApprovedScore",
        "ApprovalForms.Fields.OriginalGrade", "ApprovalForms.Fields.RequestedGrade", "ApprovalForms.Fields.Applicant", "ApprovalForms.Fields.AdjustmentType", "ApprovalForms.Fields.OriginalDate", "ApprovalForms.Fields.OriginalWeek", "ApprovalForms.Fields.OriginalPeriod", "ApprovalForms.Fields.OriginalRoom",
        "ApprovalForms.Fields.NewDate", "ApprovalForms.Fields.NewPeriod", "ApprovalForms.Fields.NewRoom", "ApprovalForms.Fields.SubstituteTeacher", "ApprovalForms.Fields.CancelledDate", "ApprovalForms.Fields.CancelledWeek",
        "ApprovalForms.Fields.TeacherName", "ApprovalForms.Fields.EmployeeNumber", "ApprovalForms.Fields.College", "ApprovalForms.Fields.TeacherTitle", "ApprovalForms.Fields.LabProject", "ApprovalForms.Fields.ProjectCode", "ApprovalForms.Fields.RecordCount", "ApprovalForms.Fields.HandledBy", "ApprovalForms.Fields.HandledAt", "ApprovalForms.Fields.WithdrawnAt", "ApprovalForms.Fields.GradeChangeId"
    };
    public static byte[] Generate(string institutionName, string title, IReadOnlyList<(string Label, string Value)> fields, DateTimeOffset downloadedAt, IReadOnlyList<string>? archiveDepartments = null)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
        {
            var main = document.AddMainDocumentPart();
            var footer = main.AddNewPart<FooterPart>();
            var beijingTime = downloadedAt.ToOffset(TimeSpan.FromHours(8));
            footer.Footer = new Footer(new Paragraph(
                new ParagraphProperties(new Justification { Val = JustificationValues.Right }),
                TextRun(SharedResourceText.Get("ApprovalForms.Formatting.DownloadedAt", beijingTime), "宋体", "28")));
            footer.Footer.Save();
            var body = new Body();
            main.Document = new Document(body);
            body.Append(new Paragraph(new ParagraphProperties(new Justification { Val = JustificationValues.Center }),
                TextRun(institutionName, "方正小标宋简体", "44")));
            var translatedTitle = SharedResourceText.Get(title);
            var suffix = SharedResourceText.Get("ApprovalForms.Formatting.TitleSuffix");
            var heading = new Paragraph(new ParagraphProperties(new Justification { Val = JustificationValues.Center }));
            if (translatedTitle.EndsWith(suffix, StringComparison.Ordinal))
                heading.Append(TextRun(translatedTitle[..^suffix.Length], "宋体", "36"), TextRun(suffix, "黑体", "32"));
            else
                heading.Append(TextRun(translatedTitle, "宋体", "36"));
            body.Append(heading);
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
                ("ApprovalForms.Fields.Name", "ApprovalForms.Fields.StudentNumber"), ("ApprovalForms.Fields.CourseCode", "ApprovalForms.Fields.Credits"), ("ApprovalForms.Fields.Hours", "ApprovalForms.Fields.Teachers"),
                ("ApprovalForms.Fields.ClassCode", "ApprovalForms.Fields.ClassName"), ("ApprovalForms.Fields.AssessmentBatch", "ApprovalForms.Fields.AssessmentDimension"), ("ApprovalForms.Fields.ItemCategory", "ApprovalForms.Fields.ItemLevel"),
                ("ApprovalForms.Fields.OccurredOn", "ApprovalForms.Fields.SubmittedAt"), ("ApprovalForms.Fields.ClaimedScore", "ApprovalForms.Fields.ApprovedScore"), ("ApprovalForms.Fields.CourseCode", "ApprovalForms.Fields.ClassCode"),
                ("ApprovalForms.Fields.OriginalGrade", "ApprovalForms.Fields.RequestedGrade"), ("ApprovalForms.Fields.OriginalDate", "ApprovalForms.Fields.OriginalWeek"), ("ApprovalForms.Fields.OriginalPeriod", "ApprovalForms.Fields.OriginalRoom"),
                ("ApprovalForms.Fields.NewDate", "ApprovalForms.Fields.NewPeriod"), ("ApprovalForms.Fields.CancelledDate", "ApprovalForms.Fields.CancelledWeek"), ("ApprovalForms.Fields.TeacherName", "ApprovalForms.Fields.EmployeeNumber"),
                ("ApprovalForms.Fields.College", "ApprovalForms.Fields.TeacherTitle"), ("ApprovalForms.Fields.Hours", "ApprovalForms.Fields.TeachingTerm"), ("ApprovalForms.Fields.LabProject", "ApprovalForms.Fields.ProjectCode"), ("ApprovalForms.Fields.RecordCount", "ApprovalForms.Fields.CurrentStatus")
            };
            for (var i = 0; i < fields.Count; i++)
            {
                var (label, value) = fields[i];
                if (i + 1 < fields.Count && pairs.Contains((label, fields[i + 1].Label)))
                {
                    var next = fields[++i];
                    table.Append(new TableRow(Cell(SharedResourceText.Get(label), 1500, center: true), Cell(value, 3000, center: ShouldCenter(label, value)),
                        Cell(SharedResourceText.Get(next.Label), 1500, center: true), Cell(next.Value, 3000, center: ShouldCenter(next.Label, next.Value))));
                }
                else table.Append(new TableRow(Cell(SharedResourceText.Get(label), 1500, center: true), Cell(value, 7500, 3, ShouldCenter(label, value))));
            }
            body.Append(table);
            var departments = archiveDepartments?.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.Ordinal).ToArray() ?? [];
            body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { Before = "160" }),
                TextRun(SharedResourceText.Get("ApprovalForms.Formatting.ArchiveDepartments", departments.Length == 0 ? SharedResourceText.Get("ApprovalForms.Formatting.ArchiveNotConfigured") : string.Join(SharedResourceText.Get("ApprovalForms.Formatting.ListSeparator"), departments)), "宋体", "28")));
            body.Append(new SectionProperties(new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(footer) },
                new PageSize { Width = 11906, Height = 16838 },
                new PageMargin { Top = 1134, Bottom = 1134, Left = 1134, Right = 1134 }));
            main.Document.Save();
        }
        return stream.ToArray();
    }

    private static bool ShouldCenter(string label, string value) => CenteredValues.Contains(label)
        && value.Length <= 30 && !value.Contains('\n') && !value.Contains('\r');

    private static TableCell Cell(string value, int width, int span = 1, bool center = false) => new(
        new TableCellProperties(new TableCellWidth { Width = width.ToString(), Type = TableWidthUnitValues.Dxa },
            new GridSpan { Val = span }, new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }),
        new Paragraph(new ParagraphProperties(new Justification { Val = center ? JustificationValues.Center : JustificationValues.Left }),
            TextRun(value, "宋体", "28")));

    private static Run TextRun(string value, string chineseFont, string size) => new(
        new RunProperties(new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman",
                EastAsia = chineseFont, ComplexScript = "Times New Roman" },
            new FontSize { Val = size }, new FontSizeComplexScript { Val = size }),
        new Text(value) { Space = SpaceProcessingModeValues.Preserve });
}
