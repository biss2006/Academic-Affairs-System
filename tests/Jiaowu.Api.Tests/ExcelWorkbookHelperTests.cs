using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Jiaowu.Api.Infrastructure.Excel;
using Microsoft.AspNetCore.Http;

namespace Jiaowu.Api.Tests;

public sealed class ExcelWorkbookHelperTests
{
    [Theory]
    [InlineData("zh-CN", "填写说明", "工号")]
    [InlineData("en-US", "Instructions", "Staff number")]
    public async Task Workbook_round_trip_preserves_headers_and_values(
        string exportLocale, string guideName, string expectedHeader)
    {
        string[] headerKeys = ["TeacherNumber", "Name", "HireDate"];
        byte[] bytes;
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(exportLocale);
            var headers = TabularExport.LocalizeHeaders(headerKeys);
            Assert.Equal(expectedHeader, headers[0]);
            bytes = ExcelWorkbookHelper.Create(
                "教师档案",
                headers,
                [new object?[] { "T001", "陈老师", new DateOnly(2026, 9, 1) }],
                ["测试说明"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
        using var archive = new ZipArchive(new MemoryStream(bytes));
        var workbook = XDocument.Load(archive.GetEntry("xl/workbook.xml")!.Open());
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        Assert.Contains(workbook.Descendants(ns + "sheet"), sheet => (string?)sheet.Attribute("name") == guideName);
        await using var stream = new MemoryStream(bytes);
        var file = new FormFile(stream, 0, bytes.Length, "file", "teachers.xlsx");

        var rows = await ExcelWorkbookHelper.ReadAsync(
            file,
            TabularExport.DefaultHeaders(headerKeys),
            CancellationToken.None,
            localizedHeaderKeys: headerKeys);

        var row = Assert.Single(rows);
        Assert.Equal(2, row.RowNumber);
        Assert.Equal("T001", row["工号"]);
        Assert.Equal("陈老师", row["姓名"]);
        Assert.Equal("2026-09-01", row["入职日期"]);
    }

    [Fact]
    public async Task Workbook_reader_rejects_missing_required_headers()
    {
        var bytes = ExcelWorkbookHelper.Create(
            "账号导入",
            ["登录账号"],
            [new object?[] { "admin" }]);
        await using var stream = new MemoryStream(bytes);
        var file = new FormFile(stream, 0, bytes.Length, "file", "users.xlsx");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            ExcelWorkbookHelper.ReadAsync(
                file,
                ["登录账号", "角色"],
                CancellationToken.None));

        Assert.Contains("角色", exception.Message);
    }
    [Fact]
    public async Task Template_validation_survives_save_and_empty_rows_do_not_become_import_records()
    {
        var bytes = ExcelWorkbookHelper.Create("课程库导入",
            ["课程编码", "课程性质", "学分", "总学时"], [], ["说明"], validateTemplate: true);
        using var archive = new ZipArchive(new MemoryStream(bytes));
        var entry = archive.GetEntry("xl/worksheets/sheet2.xml")!;
        var xml = XDocument.Load(entry.Open());
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var rules = xml.Descendants(ns + "dataValidation").ToArray();
        Assert.Contains(rules, x => (string?)x.Attribute("sqref") == "B2:B2001" && (string?)x.Attribute("type") == "list");
        Assert.Contains(rules, x => (string?)x.Attribute("sqref") == "C2:C2001" && (string?)x.Attribute("type") == "decimal");
        Assert.Contains(rules, x => (string?)x.Attribute("sqref") == "D2:D2001" && (string?)x.Attribute("type") == "whole");
        await using var stream = new MemoryStream(bytes);
        var file = new FormFile(stream, 0, bytes.Length, "file", "template.xlsx");
        Assert.Empty(await ExcelWorkbookHelper.ReadAsync(file, ["课程编码"], CancellationToken.None));
    }

    [Fact]
    public void Dynamic_grade_columns_are_validated_without_touching_total_formula()
    {
        var bytes = ExcelWorkbookHelper.Create("成绩导入",
            ["学号", "姓名", "班级", "平时成绩", "作业", "期末成绩", "总分（自动计算）", "最终评价", "考试状态", "备注"],
            [new object?[] { "001", "学生", "班级" }], ["说明"],
            (sheet, row) => sheet.Cell(row, 7).FormulaA1 = "=1+1", validateTemplate: true);
        using var archive = new ZipArchive(new MemoryStream(bytes));
        var xml = XDocument.Load(archive.GetEntry("xl/worksheets/sheet2.xml")!.Open());
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var rules = xml.Descendants(ns + "dataValidation").ToArray();
        Assert.Contains(rules, x => (string?)x.Attribute("sqref") == "D2:F2001");
        Assert.DoesNotContain(rules, x => (string?)x.Attribute("sqref") == "G2:G2001");
        Assert.Contains(xml.Descendants(ns + "c"), x => (string?)x.Attribute("r") == "G2" && x.Element(ns + "f") is not null);
    }
}
