using Jiaowu.Api.Infrastructure.Localization;
using ClosedXML.Excel;

namespace Jiaowu.Api.Infrastructure.Excel;

/// <summary>Input guidance for the system's import templates. Server validation remains authoritative.</summary>
internal static class ExcelTemplateValidation
{
    private const int LastRow = 2001;

    public static void Apply(string name, IXLWorksheet sheet, IReadOnlyList<string> headers,
        IReadOnlyList<string>? evaluationOptions, decimal? maximumScore)
    {
        var isAttendanceSheet = name == SharedResourceText.Get("Exports.FileNames.AttendanceSheet");
        var isGradeSheet = name == SharedResourceText.Get("ExcelImport.Grades.Sheet");
        // Only explicitly listed import sheets are configured; exports retain their existing behavior.
        var isLabSheet = name == SharedResourceText.Get("ExcelImport.LabGrades.Sheet");
        var isOtherExam = name == SharedResourceText.Get("ExcelImport.OtherExams.Sheet");
        if (!isOtherExam && !isLabSheet && !isGradeSheet && !isAttendanceSheet && name is not ("数据导入" or "档案导入" or "课程库导入" or "账号导入" or
            "宿舍基础数据" or "宿舍卫生成绩导入" or "体测数据" or
            "余额批量调整" or "学费名单导入")) return;

        void Each(string header, Action<int> apply)
        {
            for (var i = 0; i < headers.Count; i++)
                if (headers[i] == header) apply(i + 1);
        }
        IXLRange Range(int column) => sheet.Range(2, column, LastRow, column);
        void Text(string header) => Each(header, c => Range(c).Style.NumberFormat.Format = "@");
        void List(string header, string values) => Each(header, c => ListColumn(c, values));
        void ListColumn(int c, string values)
        {
            var v = Range(c).CreateDataValidation();
            v.List($"\"{values}\"");
            Setup(v, SharedResourceText.Get("ExcelImport.Validation.SelectOption"));
        }
        void Number(string header, double min, double max, bool integer = false) =>
            Each(header, c => NumberColumn(c, min, max, integer));
        void NumberColumn(int c, double min, double max, bool integer = false)
        {
            var v = Range(c).CreateDataValidation();
            if (integer) v.WholeNumber.Between((int)min, (int)max);
            else v.Decimal.Between(min, max);
            Setup(v, integer ? SharedResourceText.Get("ExcelImport.Validation.Integer") : SharedResourceText.Get("ExcelImport.Validation.Number"));
        }
        void Date(string header) => Each(header, c =>
        {
            var range = Range(c);
            range.Style.DateFormat.Format = "yyyy-mm-dd";
            var v = range.CreateDataValidation();
            v.Date.Between(new DateTime(1900, 1, 1), new DateTime(9999, 12, 31));
            Setup(v, SharedResourceText.Get("ExcelImport.Validation.Date"));
        });

        foreach (var header in headers.Where(h => h.Contains("编码") || h.Contains("学号") ||
                     h.Contains("工号") || h.Contains("电话") || h == "证件号码" ||
                     h is "房间号" or "床位号" or "登录账号")) Text(header);

        if (isOtherExam)
        {
            Text(SharedResourceText.Get("Exports.Columns.StudentNumber"));
            Number(SharedResourceText.Get("Exports.Columns.OtherExamScore"), 0, (double)(maximumScore ?? 1000000000m));
            List(SharedResourceText.Get("Exports.Columns.OtherExamPassed"),
                string.Join(",", SharedResourceText.Get("Exports.Values.Pass"), SharedResourceText.Get("Exports.Values.Fail")));
            return;
        }

        if (isLabSheet)
        {
            Text(SharedResourceText.Get("Exports.Columns.StudentNumber"));
            ListColumn(4, string.Join(",",
                SharedResourceText.Get("ExcelImport.LabGrades.Status.Pending"),
                SharedResourceText.Get("ExcelImport.LabGrades.Status.Completed"),
                SharedResourceText.Get("ExcelImport.LabGrades.Status.Absent"),
                SharedResourceText.Get("ExcelImport.LabGrades.Status.Excused"),
                SharedResourceText.Get("ExcelImport.LabGrades.Status.Makeup"),
                SharedResourceText.Get("ExcelImport.LabGrades.Status.Exempt")));
            var itemCount = (headers.Count - 11) / 2;
            for (var column = 5; column < 5 + itemCount; column++) NumberColumn(column, 0, 100);
            var flags = string.Join(",", SharedResourceText.Get("Exports.Values.Yes"), SharedResourceText.Get("Exports.Values.No"));
            ListColumn(5 + itemCount, flags);
            ListColumn(11 + itemCount, flags);
            NumberColumn(6 + itemCount, 1, 20, true);
            return;
        }

        if (isGradeSheet)
        {
            Text(SharedResourceText.Get("Exports.Columns.StudentNumber"));
            for (var c = 4; c <= headers.Count - 4; c++) NumberColumn(c, 0, 100);
            ListColumn(headers.Count - 1, string.Join(",",
                SharedResourceText.Get("Exports.Values.Exam.Normal"),
                SharedResourceText.Get("Exports.Values.Exam.Absent"),
                SharedResourceText.Get("Exports.Values.Exam.Deferred"),
                SharedResourceText.Get("Exports.Values.Exam.Exempt"),
                SharedResourceText.Get("Exports.Values.Exam.Makeup"),
                SharedResourceText.Get("Exports.Values.Exam.Disqualified")));
            if (evaluationOptions is { Count: > 0 }) ListColumn(headers.Count - 2, string.Join(",", evaluationOptions));
            return;
        }

        if (isAttendanceSheet)
        {
            Text(SharedResourceText.Get("Exports.Columns.StudentNumber"));
            List(SharedResourceText.Get("Exports.Columns.AttendanceStatus"), string.Join(",",
                SharedResourceText.Get("Attendance.Status.Present"),
                SharedResourceText.Get("Attendance.Status.Absent"),
                SharedResourceText.Get("Attendance.Status.Late"),
                SharedResourceText.Get("Attendance.Status.Leave"),
                SharedResourceText.Get("Attendance.Status.Excused")));
            return;
        }

        switch (name)
        {
            case "数据导入":
                List("状态", "启用,停用"); List("当前学期", "是,否"); List("学期季", "秋季,春季,夏季");
                Number("学制", 1, 8, true); Number("年级", 2000, 2200, true);
                Number("容量", 1, 1000, true); Number("排序", 0, int.MaxValue, true);
                Date("开始日期"); Date("结束日期"); break;
            case "档案导入":
                List("性别", "男,女,未设置"); List("任职状态", "在职,离岗,退休,离职");
                List("教师类别", "校内,外聘"); List("学籍状态", "在籍,休学,保留学籍,毕业,退学");
                Number("入学年级", 2000, 2200, true);
                Date("入职日期"); Date("入学日期"); Date("出生日期"); break;
            case "课程库导入":
                List("课程性质", "通识必修,专业必修,专业选修,通识选修,实践课程");
                List("考核方式", "考试,考查"); List("成绩评价方式", "百分制,合格/不合格,ABCDE等级制");
                List("启用状态", "是,否"); Number("学分", 0.1, 99);
                Number("总学时", 1, 1000, true); Number("讲授学时", 0, 1000, true);
                Number("实践学时", 0, 1000, true); Number("排序", 0, int.MaxValue, true); break;
            case "账号导入": List("状态", "启用,停用"); break;
            case "宿舍基础数据":
                List("楼栋住宿性别", "不限,男生,女生"); List("房间住宿性别", "不限,男生,女生");
                List("楼栋状态", "启用,停用"); List("房间状态", "启用,停用"); List("床位状态", "启用,停用");
                Number("楼层数", 1, 100, true); Number("所在楼层", 1, 100, true); Date("入住日期"); break;
            case "宿舍卫生成绩导入":
                foreach (var h in new[] { "地面卫生", "床铺整洁", "物品摆放", "设施卫生", "安全规范" }) Number(h, 0, 20);
                List("是否违纪", "是,否"); break;
            case "体测数据":
                List("状态", "正常,缺测,缓测,免测"); Number("年级", int.MinValue, int.MaxValue, true);
                foreach (var h in headers.Skip(3).Take(8)) Number(h, -1e100, 1e100); break;
            case "余额批量调整": Number("调整金额", -1e100, 1e100); break;
            case "学费名单导入": Number("基础学费", 0, 1e100); Number("住宿费", 0, 1e100); break;
        }
    }

    private static void Setup(IXLDataValidation validation, string message)
    {
        validation.IgnoreBlanks = true;
        validation.ShowErrorMessage = true;
        validation.ErrorStyle = XLErrorStyle.Stop;
        validation.ErrorTitle = SharedResourceText.Get("ExcelImport.Validation.Title");
        validation.ErrorMessage = message;
    }
}

