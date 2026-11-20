using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Jiaowu.Api.Infrastructure.Approvals;

public static class ApprovalFormWordGenerator
{
    private static readonly HashSet<string> CenteredValues = new(StringComparer.Ordinal)
    {
        "申请编号", "姓名", "学号", "行政班", "原行政班", "目标行政班", "异动类型", "涉及学期",
        "课程", "课程编号", "学分", "学时", "授课教师", "教学班编号", "教学班名称", "开课学期",
        "被替代课程", "替代课程", "请假类型", "审核结果", "审核人", "申请时间", "审核时间",
        "开始时间（UTC）", "结束时间（UTC）", "申请时间（UTC）", "审核时间（UTC）", "入伍日期", "退役日期",
        "申请类型", "原床位", "期望楼栋", "期望房间", "当前状态", "分配床位",
        "测评批次", "测评维度", "项目名称", "项目类别", "项目级别", "发生日期", "申报分值", "核定分值",
        "修改前成绩", "申请后成绩", "申请人", "调整类型", "原上课日期", "原上课周次", "原上课节次", "原上课教室",
        "调整后日期", "调整后节次", "调整后教室", "代课教师", "停课日期", "停课周次",
        "教师姓名", "教师工号", "所属学院", "职称", "实验项目", "项目编号", "记录数量", "处理人", "处理时间", "撤回时间", "成绩修改编号"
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
                ("教学班编号", "教学班名称"), ("测评批次", "测评维度"), ("项目类别", "项目级别"),
                ("发生日期", "申请时间"), ("申报分值", "核定分值"), ("课程编号", "教学班编号"),
                ("修改前成绩", "申请后成绩"), ("原上课日期", "原上课周次"), ("原上课节次", "原上课教室"),
                ("调整后日期", "调整后节次"), ("停课日期", "停课周次"), ("教师姓名", "教师工号"),
                ("所属学院", "职称"), ("学时", "开课学期"), ("实验项目", "项目编号"), ("记录数量", "当前状态")
            };
            for (var i = 0; i < fields.Count; i++)
            {
                var (label, value) = fields[i];
                if (i + 1 < fields.Count && pairs.Contains((label, fields[i + 1].Label)))
                {
                    var next = fields[++i];
                    table.Append(new TableRow(Cell(label, 1500, center: true), Cell(value, 3000, center: ShouldCenter(label, value)),
                        Cell(next.Label, 1500, center: true), Cell(next.Value, 3000, center: ShouldCenter(next.Label, next.Value))));
                }
                else table.Append(new TableRow(Cell(label, 1500, center: true), Cell(value, 7500, 3, ShouldCenter(label, value))));
            }
            body.Append(table);
            var departments = archiveDepartments?.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.Ordinal).ToArray() ?? [];
            body.Append(new Paragraph(new ParagraphProperties(new SpacingBetweenLines { Before = "160" }),
                TextRun("存档部门：" + (departments.Length == 0 ? "未配置" : string.Join("、", departments)), "宋体", "28")));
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
