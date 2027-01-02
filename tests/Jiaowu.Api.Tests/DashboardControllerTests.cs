using Jiaowu.Api.Controllers;
using Jiaowu.Api.Modules.Dashboard.Application.Queries;
using Jiaowu.Api.Modules.Dashboard.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Localization;
using System.Globalization;

namespace Jiaowu.Api.Tests;

public sealed class DashboardControllerTests
{
    [Theory]
    [InlineData(SystemRoles.Student)]
    [InlineData(SystemRoles.Teacher)]
    public async Task Greeting_aggregates_current_term_in_at_most_four_queries(string role)
    {
        var commands = 0;
        await using var database = await DashboardDatabase.CreateAsync(_ => commands++);
        var db = database.Db;
        var scope = new TestDataScope(null, DataScope.Self, role);
        db.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "test", DisplayName = "Test" });
        var student = db.Students.Local.Single(x => x.StudentNumber == "S01");
        var teacher = db.Teachers.Local.Single(x => x.TeacherNumber == "T01");
        if (role == SystemRoles.Student)
            student.UserId = scope.Current.UserId;
        else
            teacher.UserId = scope.Current.UserId;
        foreach (var task in db.TeachingTasks.Local)
        {
            var first = task.TaskNumber == "TASK01";
            task.Teachers.Add(new TeachingTaskTeacher { Teacher = teacher });
            db.Add(new GradeSheet
            {
                TeachingTask = task,
                Status = first ? GradeSheetStatus.Published : GradeSheetStatus.Submitted,
                Records = [new GradeRecord
                {
                    Student = student,
                    TotalScore = first ? 59.5m : 0m,
                    ExamStatus = first ? GradeExamStatus.Normal : GradeExamStatus.Absent,
                    PublishedAt = first ? null : DateTime.UtcNow
                }]
            });
        }
        await db.SaveChangesAsync();
        var localizer = new TestStringLocalizer();
        var controller = new DashboardController(db, scope, localizer);
        commands = 0;
        var result = await controller.GetGreeting(default);
        var greeting = Assert.IsType<DashboardGreeting>(Assert.IsType<OkObjectResult>(result.Result).Value);
        if (role == SystemRoles.Student)
        {
            Assert.Equal(localizer["Dashboard.Unit.Courses", 2].Value, greeting.Insights[1].Value);
            Assert.Equal(localizer["Dashboard.Student.Average", 59.5m].Value, greeting.Insights[1].Hint);
            Assert.Equal(localizer["Dashboard.Unit.Courses", 1].Value, greeting.Insights[2].Value);
        }
        else
        {
            Assert.Equal(localizer["Dashboard.Unit.Classes", 2].Value, greeting.Insights[0].Value);
            Assert.Equal(localizer["Dashboard.Unit.Hours", 64].Value, greeting.Insights[0].Hint);
            Assert.Equal(localizer["Dashboard.Unit.Sheets", 0].Value, greeting.Insights[1].Value);
            Assert.Equal(localizer["Dashboard.Unit.Sheets", 1].Value, greeting.Insights[2].Value);
        }
        Assert.InRange(commands, 1, 4);
    }

    [Theory]
    [InlineData(SystemRoles.CollegeAdmin, 1, 2, 1)]
    [InlineData(SystemRoles.AcademicAdmin, 2, 3, 1)]
    [InlineData(SystemRoles.Teacher, 0, 0, 0)]
    public async Task Pending_counts_are_scoped_and_batched(string role, int applications, int general, int queries)
    {
        var commands = 0;
        await using var database = await DashboardDatabase.CreateAsync(_ => commands++);
        var db = database.Db;
        var student = db.Students.Local.Single(x => x.StudentNumber == "S01");
        var first = db.TeachingTasks.Local.Single(x => x.TaskNumber == "TASK01");
        var second = db.TeachingTasks.Local.Single(x => x.TaskNumber == "TASK02");
        db.AddRange(
            new ClassroomReservation
            {
                ApplicantUser = new ApplicationUser { UserName = "applicant", DisplayName = "Applicant" },
                ApplicantName = "Applicant",
                ApplicantCollegeId = database.FirstCollegeId,
                AcademicTermId = first.AcademicTermId,
                Classroom = new Classroom
                {
                    Code = "R01", Name = "Room",
                    Building = new Building { Code = "B01", Name = "Building", Campus = new Campus { Code = "C01", Name = "Campus" } }
                },
                Purpose = "Test",
                ContactPhone = "123456"
            },
            new CourseExemption { Student = student, TeachingTask = first, Reason = "A" },
            new DeferredExam { Student = student, TeachingTask = first, Reason = "B" },
            new CourseExemption { Student = student, TeachingTask = second, Reason = "C" },
            new DeferredExam { Student = student, TeachingTask = second, Reason = "D", Status = ApprovalStatus.Approved });
        await db.SaveChangesAsync();

        Guid? college = role == SystemRoles.AcademicAdmin ? null : database.FirstCollegeId;
        var scope = new TestDataScope(college, college.HasValue ? DataScope.College : DataScope.All, role);
        commands = 0;
        var pending = await new DashboardPendingQuery(db).LoadPendingAsync(scope.Current, college, default);
        Assert.Equal(applications, pending.TeacherApplications);
        Assert.Equal(general, pending.GeneralApprovals);
        Assert.Equal(role == SystemRoles.CollegeAdmin ? 1 : 0, pending.ClassroomReservations);
        Assert.Equal(0, pending.GradeSheets);
        Assert.Equal(queries, commands);
    }

    [Fact]
    public void MySql_pending_counts_aggregate_each_source_before_combining()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=design;").Options);
        var query = new DashboardPendingQuery(db);
        var college = query.PendingCounts(true, Guid.NewGuid()).ToQueryString();
        var school = query.PendingCounts(false, null).ToQueryString();
        Assert.Equal(10, college.Split("COUNT(").Length - 1);
        Assert.Equal(9, school.Split("COUNT(").Length - 1);
        Assert.Contains("UNION ALL", college);
        Assert.Contains("ApplicantCollegeId", college);
        Assert.DoesNotContain("ApplicantCollegeId", school);
    }

    [Fact]
    public async Task College_dashboard_is_scoped_and_only_counts_actionable_stage()
    {
        await using var database = await DashboardDatabase.CreateAsync();
        foreach (var task in database.Db.TeachingTasks.Local)
            database.Db.Add(new GradeSheet
            {
                TeachingTask = task,
                Status = task.TaskNumber == "TASK01" ? GradeSheetStatus.Submitted : GradeSheetStatus.Published
            });
        await database.Db.SaveChangesAsync();
        var controller = new DashboardController(
            database.Db,
            new TestDataScope(
                database.FirstCollegeId,
                DataScope.College,
                SystemRoles.CollegeAdmin),
            new TestStringLocalizer());

        var result = await controller.Get(CancellationToken.None);

        var response = Assert.IsType<DashboardResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        var greeting = await controller.GetGreeting(default);
        var standalone = Assert.IsType<DashboardGreeting>(Assert.IsType<OkObjectResult>(greeting.Result).Value);
        Assert.Equal("Manager", standalone.Role);
        Assert.Equal(response.Greeting.Role, standalone.Role);
        Assert.Equal("College", response.Audience.Level);
        Assert.Equal("第一学院", response.Audience.ScopeName);
        Assert.Equal(1, response.Counts.Students);
        Assert.Equal(1, response.Counts.Teachers);
        Assert.Equal(1, response.Counts.TeachingTasks);
        Assert.Equal(1, response.Counts.PublishedTeachingTasks);
        Assert.Equal(1, response.Counts.GradeSheets);
        Assert.Equal(0, response.Counts.PublishedGradeSheets);
        Assert.Equal(1, response.Counts.SubmittedGradeSheets);
        Assert.Equal(1, response.Pending.GradeSheets);
        Assert.Equal(1, response.Pending.TeacherApplications);
        Assert.Equal(1, response.Pending.StudentStatusChanges);
    }

    [Fact]
    public async Task Dashboard_without_current_term_keeps_people_counts_and_skips_term_queries()
    {
        var commands = 0;
        await using var database = await DashboardDatabase.CreateAsync(_ => commands++);
        database.Db.AcademicTerms.Local.Single().IsCurrent = false;
        await database.Db.SaveChangesAsync();
        var controller = new DashboardController(database.Db,
            new TestDataScope(null, DataScope.All, SystemRoles.Leader), new TestStringLocalizer());

        commands = 0;
        var result = await controller.Get(default);
        var response = Assert.IsType<DashboardResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Null(response.CurrentTerm);
        Assert.Equal(2, response.Counts.Students);
        Assert.Equal(2, response.Counts.Teachers);
        Assert.Equal(0, response.Counts.TeachingTasks);
        Assert.Equal(0, response.Counts.GradeSheets);
        Assert.Equal(0, response.Counts.CourseEnrollments);
        Assert.InRange(commands, 1, 4);
    }

    [Fact]
    public async Task School_dashboard_uses_school_stage_and_all_colleges()
    {
        await using var database = await DashboardDatabase.CreateAsync();
        var controller = new DashboardController(
            database.Db,
            new TestDataScope(
                null,
                DataScope.All,
                SystemRoles.AcademicAdmin),
            new TestStringLocalizer());

        var result = await controller.Get(CancellationToken.None);

        var response = Assert.IsType<DashboardResponse>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("School", response.Audience.Level);
        Assert.Equal(2, response.Counts.Students);
        Assert.Equal(2, response.Counts.Teachers);
        Assert.Equal(2, response.Counts.TeachingTasks);
        Assert.Equal(2, response.Pending.TeacherApplications);
        Assert.Equal(1, response.Pending.StudentStatusChanges);
    }

    private sealed class DashboardDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection;

        private DashboardDatabase(
            SqliteConnection connection,
            AppDbContext db,
            Guid firstCollegeId)
        {
            this.connection = connection;
            Db = db;
            FirstCollegeId = firstCollegeId;
        }

        public AppDbContext Db { get; }
        public Guid FirstCollegeId { get; }

        public static async Task<DashboardDatabase> CreateAsync(Action<string>? onCommand = null)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection);
            if (onCommand != null)
                options.LogTo(onCommand, [RelationalEventId.CommandExecuted]);
            var db = new AppDbContext(options.Options);
            await db.Database.EnsureCreatedAsync();

            var term = new AcademicTerm
            {
                Code = "2026-1",
                Name = "2026—2027 学年第一学期",
                AcademicYear = "2026-2027",
                Season = TermSeason.Autumn,
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = new DateOnly(2027, 1, 15),
                IsCurrent = true
            };
            var firstCollege = new College
            {
                Code = "C01",
                Name = "第一学院"
            };
            var secondCollege = new College
            {
                Code = "C02",
                Name = "第二学院"
            };
            var firstMajor = CreateMajor("M01", firstCollege);
            var secondMajor = CreateMajor("M02", secondCollege);
            var firstClass = CreateClass("CL01", firstMajor);
            var secondClass = CreateClass("CL02", secondMajor);
            var firstStudent = CreateStudent("S01", firstClass);
            var secondStudent = CreateStudent("S02", secondClass);
            var firstTeacher = CreateTeacher("T01", firstCollege);
            var secondTeacher = CreateTeacher("T02", secondCollege);
            var firstCourse = CreateCourse("COURSE01", firstCollege);
            var secondCourse = CreateCourse("COURSE02", secondCollege);
            var firstTask = CreateTask("TASK01", term, firstCourse);
            var secondTask = CreateTask("TASK02", term, secondCourse);

            db.AddRange(
                term,
                firstCollege,
                secondCollege,
                firstMajor,
                secondMajor,
                firstClass,
                secondClass,
                firstStudent,
                secondStudent,
                firstTeacher,
                secondTeacher,
                firstCourse,
                secondCourse,
                firstTask,
                secondTask,
                new TeacherCourseApplication
                {
                    AcademicTerm = term,
                    Teacher = firstTeacher,
                    Course = firstCourse,
                    Status = TeacherCourseApplicationStatus.Pending
                },
                new TeacherCourseApplication
                {
                    AcademicTerm = term,
                    Teacher = secondTeacher,
                    Course = secondCourse,
                    Status = TeacherCourseApplicationStatus.Pending
                },
                CreateStatusChange(
                    firstStudent,
                    StudentStatusChangeState.CounselorApproved),
                CreateStatusChange(
                    firstStudent,
                    StudentStatusChangeState.CollegeApproved),
                CreateStatusChange(
                    secondStudent,
                    StudentStatusChangeState.Submitted));
            await db.SaveChangesAsync();

            return new DashboardDatabase(connection, db, firstCollege.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
        }

        private static Major CreateMajor(string code, College college) => new()
        {
            Code = code,
            Name = $"专业 {code}",
            College = college,
            DegreeType = "本科"
        };

        private static AdministrativeClass CreateClass(
            string code,
            Major major) => new()
        {
            Code = code,
            Name = $"班级 {code}",
            Major = major,
            Grade = 2026
        };

        private static Student CreateStudent(
            string number,
            AdministrativeClass administrativeClass) => new()
        {
            StudentNumber = number,
            Name = $"学生 {number}",
            AdministrativeClass = administrativeClass,
            EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1),
            Status = StudentStatus.Active
        };

        private static Teacher CreateTeacher(
            string number,
            College college) => new()
        {
            TeacherNumber = number,
            Name = $"教师 {number}",
            College = college,
            Status = TeacherStatus.Active
        };

        private static Course CreateCourse(string code, College college) => new()
        {
            Code = code,
            Name = $"课程 {code}",
            College = college,
            Nature = CourseNature.MajorRequired,
            Credits = 2,
            TotalHours = 32,
            LectureHours = 32,
            AssessmentMethod = AssessmentMethod.Examination
        };

        private static TeachingTask CreateTask(
            string number,
            AcademicTerm term,
            Course course) => new()
        {
            TaskNumber = number,
            Name = $"教学班 {number}",
            AcademicTerm = term,
            Course = course,
            Capacity = 40,
            Status = TeachingTaskStatus.Published
        };

        private static StudentStatusChange CreateStatusChange(
            Student student,
            StudentStatusChangeState state) => new()
        {
            Student = student,
            Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active,
            TargetStatus = StudentStatus.Suspended,
            Reason = "测试学籍异动流程",
            State = state
        };
    }

    private sealed class TestDataScope(
        Guid? collegeId,
        DataScope dataScope,
        string role) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(),
            "测试管理员",
            collegeId,
            dataScope,
            new HashSet<string> { role });
    }

    private sealed class TestStringLocalizer : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name] => Create(name, []);

        public LocalizedString this[string name, params object[] arguments] => Create(name, arguments);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];

        private static LocalizedString Create(string name, object[] arguments)
        {
            var template = ModuleResourceCatalog.GetString(name, CultureInfo.CurrentUICulture) ?? name;
            var value = arguments.Length == 0
                ? template
                : string.Format(CultureInfo.CurrentCulture, template, arguments);
            return new LocalizedString(name, value, resourceNotFound: template == name);
        }
    }
}
