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
        var isWallet = SharedResourceText.MatchesTranslation(name, "ExcelImport.Wallet.Sheet");
        var isTuition = SharedResourceText.MatchesTranslation(name, "ExcelImport.Tuition.Sheet");
        var isPersonnel = SharedResourceText.MatchesTranslation(name, "ExcelImport.Templates.PersonnelSheet");
        var isAccount = SharedResourceText.MatchesTranslation(name, "ExcelImport.Templates.AccountSheet");
        var isCourseCatalog = SharedResourceText.MatchesTranslation(name, "ExcelImport.Templates.CoursesSheet");
        var isBaseData = SharedResourceText.MatchesTranslation(name, "ExcelImport.Templates.BaseDataSheet");
        var isAttendanceSheet = name == SharedResourceText.Get("Exports.FileNames.AttendanceSheet");
        var isGradeSheet = name == SharedResourceText.Get("ExcelImport.Grades.Sheet");
        // Only explicitly listed import sheets are configured; exports retain their existing behavior.
        var isLabSheet = name == SharedResourceText.Get("ExcelImport.LabGrades.Sheet");
        var isOtherExam = name == SharedResourceText.Get("ExcelImport.OtherExams.Sheet");
        if (!isWallet && !isTuition && !isPersonnel && !isAccount && !isCourseCatalog && !isBaseData && !isOtherExam && !isLabSheet && !isGradeSheet && !isAttendanceSheet && name is not ("宿舍基础数据" or "宿舍卫生成绩导入" or "体测数据")) return;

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

        if (isWallet)
        {
            Text(SharedResourceText.Get("Exports.Columns.StudentNumber"));
            Number(SharedResourceText.Get("Exports.Columns.AdjustmentAmount"), -1e100, 1e100);
            return;
        }

        if (isTuition)
        {
            Text(SharedResourceText.Get("Exports.Columns.StudentNumber"));
            Number(SharedResourceText.Get("Exports.Columns.BaseTuition"), 0, 1e100);
            Number(SharedResourceText.Get("Exports.Columns.AccommodationFee"), 0, 1e100);
            return;
        }

        if (isAccount || isPersonnel)
        {
            foreach (var key in new[] { "Username", "StaffOrStudentNumber", "CollegeCode", "TeacherNumber",
                         "StudentNumber", "AdministrativeClassCode", "IdentityNumber", "PostalCode", "Phone", "EmergencyPhone" })
                Text(SharedResourceText.Get("Exports.Columns." + key));
            void Options(string column, params string[] keys) =>
                List(SharedResourceText.Get("Exports.Columns." + column),
                    string.Join(",", keys.Select(key => SharedResourceText.Get("Exports.Values." + key))));
            if (isAccount)
            {
                Options("Status", "Enabled", "Disabled");
                return;
            }

            Options("Gender", "Male", "Female", "GenderNotSet");
            Options("EmploymentStatus", "Employment.Active", "Employment.OnLeave", "Employment.Retired", "Employment.Departed");
            Options("TeacherType", "TeacherType.Internal", "TeacherType.External");
            Options("StudentStatus", "Enrollment.Active", "Enrollment.Suspended", "Enrollment.Retained",
                "Enrollment.Graduated", "Enrollment.Withdrawn");
            Number(SharedResourceText.Get("Exports.Columns.EnrollmentCohort"), 2000, 2200, true);
            Date(SharedResourceText.Get("Exports.Columns.HireDate"));
            Date(SharedResourceText.Get("Exports.Columns.EnrollmentDate"));
            Date(SharedResourceText.Get("Exports.Columns.DateOfBirth"));
            return;
        }

        if (isCourseCatalog)
        {
            foreach (var key in new[] { "CatalogCourseCode", "OfferingCollegeCode", "CourseCategoryCode" })
                Text(SharedResourceText.Get("Exports.Columns." + key));
            List(SharedResourceText.Get("Exports.Columns.CourseNature"), string.Join(",",
                SharedResourceText.Get("Exports.Values.CourseType.GeneralRequired"),
                SharedResourceText.Get("Exports.Values.CourseType.MajorRequired"),
                SharedResourceText.Get("Exports.Values.CourseType.MajorElective"),
                SharedResourceText.Get("Exports.Values.CourseType.GeneralElective"),
                SharedResourceText.Get("Exports.Values.CourseType.Practice")));
            List(SharedResourceText.Get("Exports.Columns.AssessmentMethod"), string.Join(",",
                SharedResourceText.Get("Exports.Values.Assessment.Examination"),
                SharedResourceText.Get("Exports.Values.Assessment.Coursework")));
            List(SharedResourceText.Get("Exports.Columns.GradeEvaluationMethod"), string.Join(",",
                SharedResourceText.Get("Exports.Values.Grading.Percentage"),
                SharedResourceText.Get("Exports.Values.Grading.PassFail"),
                SharedResourceText.Get("Exports.Values.Grading.Letter")));
            List(SharedResourceText.Get("Exports.Columns.Enabled"), string.Join(",",
                SharedResourceText.Get("Exports.Values.Yes"), SharedResourceText.Get("Exports.Values.No")));
            Number(SharedResourceText.Get("Exports.Columns.Credits"), 0.1, 99);
            Number(SharedResourceText.Get("Exports.Columns.TotalHours"), 1, 1000, true);
            Number(SharedResourceText.Get("Exports.Columns.LectureHours"), 0, 1000, true);
            Number(SharedResourceText.Get("Exports.Columns.PracticeHours"), 0, 1000, true);
            Number(SharedResourceText.Get("Exports.Columns.SortOrder"), 0, int.MaxValue, true);
            return;
        }

        if (isBaseData)
        {
            foreach (var key in new[] { "Code", "ParentCampusCode", "ParentCollegeCode", "ParentMajorCode", "ParentBuildingCode", "CounselorNumber" })
                Text(SharedResourceText.Get("Exports.Columns." + key));
            List(SharedResourceText.Get("Exports.Columns.Status"), string.Join(",",
                SharedResourceText.Get("Exports.Values.Enabled"), SharedResourceText.Get("Exports.Values.Disabled")));
            List(SharedResourceText.Get("Exports.Columns.CurrentTerm"), string.Join(",",
                SharedResourceText.Get("Exports.Values.Yes"), SharedResourceText.Get("Exports.Values.No")));
            List(SharedResourceText.Get("Exports.Columns.TermSeason"), string.Join(",",
                SharedResourceText.Get("Exports.Values.TermSeason.Autumn"),
                SharedResourceText.Get("Exports.Values.TermSeason.Spring"),
                SharedResourceText.Get("Exports.Values.TermSeason.Summer")));
            Number(SharedResourceText.Get("Exports.Columns.ProgramLength"), 1, 8, true);
            Number(SharedResourceText.Get("Exports.Columns.Cohort"), 2000, 2200, true);
            Number(SharedResourceText.Get("Exports.Columns.Capacity"), 1, 1000, true);
            Number(SharedResourceText.Get("Exports.Columns.SortOrder"), 0, int.MaxValue, true);
            Date(SharedResourceText.Get("Exports.Columns.StartDate"));
            Date(SharedResourceText.Get("Exports.Columns.EndDate"));
            return;
        }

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
