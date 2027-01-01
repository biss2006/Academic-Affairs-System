using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Tests;

public sealed class GradeAppealsControllerTests
{
    [Fact]
    public async Task Review_RejectsUnassignedTeacherAndRechecksWithdrawal()
    {
        await using var fixture = await Fixture.CreateAsync();
        var student = fixture.StudentController();
        var ct = CancellationToken.None;
        Assert.IsType<CreatedResult>(await student.Create(new(fixture.Record.Id, "Please review the final score"), ct));
        var appeal = await fixture.Db.GradeAppeals.SingleAsync();
        var decision = new ReviewGradeAppealRequest(true, "corrected", 90m, null);
        Assert.IsType<NotFoundResult>(await fixture.OtherTeacherController().Review(appeal.Id, decision, ct));
        Assert.IsType<NoContentResult>(await student.Withdraw(appeal.Id, ct));
        Assert.IsType<ConflictObjectResult>(await fixture.TeacherController().Review(appeal.Id, decision, ct));
        var stored = await fixture.Db.GradeAppeals.AsNoTracking().SingleAsync();
        Assert.Equal(GradeAppealStatus.Withdrawn, stored.Status);
        Assert.False(await fixture.Db.GradeModifications.AnyAsync());
        Assert.False(await fixture.Db.ApprovalReviewEvents.AnyAsync());
    }

    [Fact]
    public async Task Review_NotificationFailureRollsBackGradeChangeAndDecision()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Db;
        var ct = CancellationToken.None;
        Assert.IsType<CreatedResult>(await fixture.StudentController().Create(new(fixture.Record.Id, "Please check the final score"), ct));
        var id = await db.GradeAppeals.Select(x => x.Id).SingleAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_grade_notice BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'grade notification failure'); END;
            """);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            fixture.TeacherController().Review(id, new(true, "corrected", 90m, null), ct));
        Assert.Contains("grade notification failure", error.GetBaseException().Message);
        Assert.Empty(db.ChangeTracker.Entries());
        var appeal = await db.GradeAppeals.SingleAsync();
        Assert.Equal(GradeAppealStatus.Submitted, appeal.Status);
        Assert.Null(appeal.ReviewedAt);
        Assert.Null(appeal.GradeModificationId);
        Assert.False(await db.GradeModifications.AnyAsync());
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
    }

    [Fact]
    public async Task New_appeal_uses_database_window()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Record.PublishedAt = DateTime.UtcNow.AddDays(-2);
        fixture.Db.BusinessSettings.Add(new Jiaowu.Api.Domain.System.BusinessSetting {
            Id = Jiaowu.Api.Infrastructure.Configuration.BusinessSettingsReader.SettingId,
            BrandName = "品牌", InstitutionName = "学校", ProductName = "产品", ShortName = "简称", Tagline = "标语", Description = "介绍",
            IssuingOffice = "教务处", DocumentNumberPrefix = "TEST", GradeAppealWindowDays = 1
        });
        await fixture.Db.SaveChangesAsync();
        var result = await fixture.StudentController().Create(new CreateGradeAppealRequest(fixture.Record.Id, "成绩与公布的结果不一致"), CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(result);
        Assert.Empty(fixture.Db.GradeAppeals);
    }

    [Fact]
    public async Task Student_can_appeal_published_grade_but_not_duplicate_active_appeal()
    {
        await using var fixture = await Fixture.CreateAsync();
        var controller = fixture.StudentController();

        var created = await controller.Create(
            new CreateGradeAppealRequest(fixture.Record.Id, "总评成绩与课程公布的分项计算结果不一致"),
            CancellationToken.None);

        Assert.IsType<CreatedResult>(created);
        var appeal = Assert.Single(fixture.Db.GradeAppeals);
        Assert.Equal(fixture.Student.Id, appeal.StudentId);
        Assert.Equal(GradeAppealStatus.Submitted, appeal.Status);

        var duplicate = await controller.Create(
            new CreateGradeAppealRequest(fixture.Record.Id, "再次提交同一门课程成绩异议说明"),
            CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(duplicate);
    }

    [Fact]
    public async Task Review_list_orders_and_pages_before_projecting_items()
    {
        await using var fixture = await Fixture.CreateAsync();
        var earlier = new GradeAppeal
        {
            GradeRecordId = fixture.Record.Id,
            StudentId = fixture.Student.Id,
            Reason = "较早提交的成绩异议说明",
            SubmittedAt = DateTime.UtcNow.AddHours(-1)
        };
        var latest = new GradeAppeal
        {
            GradeRecordId = fixture.Record.Id,
            StudentId = fixture.Student.Id,
            Reason = "最新提交的成绩异议说明",
            SubmittedAt = DateTime.UtcNow
        };
        fixture.Db.GradeAppeals.AddRange(earlier, latest);
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.ManagerController().GetForReview(
            keyword: "CS101", page: 1, pageSize: 1,
            cancellationToken: CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var page = Assert.IsType<PagedResult<GradeAppealListItem>>(ok.Value);
        Assert.Equal(2, page.Total);
        Assert.Equal(latest.Id, Assert.Single(page.Items).Id);
        var targeted = await fixture.ManagerController().GetForReview(id: earlier.Id, cancellationToken: CancellationToken.None);
        var targetedPage = Assert.IsType<PagedResult<GradeAppealListItem>>(Assert.IsType<OkObjectResult>(targeted.Result).Value);
        Assert.Equal(earlier.Id, Assert.Single(targetedPage.Items).Id);
        var outside = await fixture.OtherTeacherController().GetForReview(id: earlier.Id, cancellationToken: CancellationToken.None);
        var outsidePage = Assert.IsType<PagedResult<GradeAppealListItem>>(Assert.IsType<OkObjectResult>(outside.Result).Value);
        Assert.Empty(outsidePage.Items);
    }

    [Fact]
    public async Task Assigned_teacher_accepts_appeal_and_creates_linked_modification()
    {
        await using var fixture = await Fixture.CreateAsync();
        var student = fixture.StudentController();
        await student.Create(
            new CreateGradeAppealRequest(fixture.Record.Id, "期末成绩录入值与教师反馈的原始分数不一致"),
            CancellationToken.None);
        var appeal = await fixture.Db.GradeAppeals.SingleAsync();

        var result = await fixture.TeacherController().Review(
            appeal.Id,
            new ReviewGradeAppealRequest(true, "核对原始试卷后确认录入错误", 88m, null),
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        appeal = await fixture.Db.GradeAppeals.SingleAsync(x => x.Id == appeal.Id);
        var decision = await fixture.Db.ApprovalReviewEvents.SingleAsync(x => x.ApprovalId == appeal.Id);
        Assert.Equal("GradeAppeal", decision.Type);
        Assert.Equal(appeal.TeacherResponse, decision.Comment);
        Assert.Equal(appeal.ReviewedAt, decision.ReviewedAt);
        Assert.Equal(GradeAppealStatus.ModificationPending, appeal.Status);
        var modification = Assert.Single(fixture.Db.GradeModifications);
        Assert.Equal(88m, modification.RequestedScore);
        Assert.Equal(appeal.Id, modification.GradeAppeal!.Id);
        Assert.IsType<ConflictObjectResult>(await fixture.TeacherController().Review(appeal.Id,
            new ReviewGradeAppealRequest(true, "repeat", 89m, null), CancellationToken.None));
        Assert.Single(fixture.Db.GradeModifications);
        Assert.Single(fixture.Db.ApprovalReviewEvents);
        var file = Assert.IsType<FileContentResult>(await student.DownloadForm(appeal.Id, CancellationToken.None));
        using var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false);
        Assert.Contains("核对原始试卷后确认录入错误", word.MainDocumentPart!.Document!.Body!.InnerText);
        Assert.Contains(modification.Id.ToString(), word.MainDocumentPart.Document.Body.InnerText);
        Assert.IsType<FileContentResult>(await fixture.TeacherController().DownloadForm(appeal.Id, CancellationToken.None));
        Assert.IsType<NotFoundResult>(await fixture.OtherTeacherController().DownloadForm(appeal.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Final_approval_applies_change_and_resolves_appeal()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.StudentController().Create(
            new CreateGradeAppealRequest(fixture.Record.Id, "成绩构成中的期末项目与原始记录不一致"),
            CancellationToken.None);
        var appeal = await fixture.Db.GradeAppeals.SingleAsync();
        await fixture.TeacherController().Review(appeal.Id,
            new ReviewGradeAppealRequest(true, "复核属实，申请更正总评成绩", 92m, null),
            CancellationToken.None);
        var modification = await fixture.Db.GradeModifications.SingleAsync();
        var approvals = new ApprovalsController(fixture.Db, fixture.ManagerScope);

        Assert.IsType<NoContentResult>(await approvals.CollegeApproveGradeMod(
            modification.Id, CancellationToken.None));
        Assert.IsType<NoContentResult>(await approvals.FinalApproveGradeMod(
            modification.Id, CancellationToken.None));

        fixture.Db.ChangeTracker.Clear();
        var updatedRecord = await fixture.Db.GradeRecords.FindAsync(fixture.Record.Id);
        var updatedAppeal = await fixture.Db.GradeAppeals.FindAsync(appeal.Id);
        Assert.Equal(92m, updatedRecord!.TotalScore);
        Assert.Equal(4m, updatedRecord.GradePoint);
        Assert.True(updatedRecord.IsPassed);
        Assert.Equal(GradeAppealStatus.Resolved, updatedAppeal!.Status);
        Assert.Contains(fixture.Db.CourseGradeStatisticsRefreshJobs,
            x => x.GradeSheetId == fixture.Sheet.Id);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        private Fixture(SqliteConnection connection, AppDbContext db,
            Student student, ApplicationUser studentUser, ApplicationUser teacherUser,
            GradeSheet sheet, GradeRecord record)
        {
            this.connection = connection; Db = db; Student = student;
            StudentUser = studentUser; TeacherUser = teacherUser; Sheet = sheet; Record = record;
            ManagerScope = Scope(Guid.NewGuid(), DataScope.All, SystemRoles.AcademicAdmin);
        }

        public AppDbContext Db { get; }
        public Student Student { get; }
        public ApplicationUser StudentUser { get; }
        public ApplicationUser TeacherUser { get; }
        public GradeSheet Sheet { get; }
        public GradeRecord Record { get; }
        public ICurrentUserDataScope ManagerScope { get; }

        public GradeAppealsController StudentController() => new(Db,
            Scope(StudentUser.Id, DataScope.Self, SystemRoles.Student),
            Options.Create(new GradeAppealOptions { WindowDays = 14 }));

        public GradeAppealsController TeacherController() => new(Db,
            Scope(TeacherUser.Id, DataScope.Self, SystemRoles.Teacher),
            Options.Create(new GradeAppealOptions { WindowDays = 14 }));

        public GradeAppealsController OtherTeacherController() => new(Db,
            Scope(Guid.NewGuid(), DataScope.Self, SystemRoles.Teacher),
            Options.Create(new GradeAppealOptions { WindowDays = 14 }));

        public GradeAppealsController ManagerController() => new(Db,
            ManagerScope,
            Options.Create(new GradeAppealOptions { WindowDays = 14 }));

        public static async Task<Fixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection).Options);
            await db.Database.EnsureCreatedAsync();
            var college = new College { Code = "C01", Name = "计算机学院" };
            var major = new Major { Code = "M01", Name = "计算机", CollegeId = college.Id, DegreeType = "工学" };
            var administrativeClass = new AdministrativeClass { Code = "C2026", Name = "计科一班", MajorId = major.Id, Grade = 2026 };
            var studentUser = User("2026001", "学生一");
            var teacherUser = User("T001", "教师一");
            var student = new Student { StudentNumber = "2026001", Name = "学生一", UserId = studentUser.Id,
                AdministrativeClassId = administrativeClass.Id, EnrollmentYear = 2026,
                EnrollmentDate = new DateOnly(2026, 9, 1), Status = StudentStatus.Active };
            var teacher = new Teacher { TeacherNumber = "T001", Name = "教师一", UserId = teacherUser.Id,
                CollegeId = college.Id, Title = "讲师", HireDate = new DateOnly(2020, 9, 1) };
            var term = new AcademicTerm { Code = "2026-1", Name = "2026秋", AcademicYear = "2026-2027",
                Season = TermSeason.Autumn, StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 20) };
            var course = new Course { Code = "CS101", Name = "程序设计", CollegeId = college.Id, Credits = 3,
                TotalHours = 48, LectureHours = 32, PracticeHours = 16,
                Nature = CourseNature.MajorRequired, AssessmentMethod = AssessmentMethod.Examination };
            var task = new TeachingTask { TaskNumber = "2026-CS101-01", Name = "程序设计教学班",
                AcademicTermId = term.Id, CourseId = course.Id, Capacity = 50, Status = TeachingTaskStatus.Published,
                Teachers = [new TeachingTaskTeacher { TeacherId = teacher.Id, IsPrimary = true }] };
            var sheet = new GradeSheet { TeachingTaskId = task.Id, Status = GradeSheetStatus.Published,
                PublishedAt = DateTime.UtcNow.AddDays(-1), EvaluationMethod = GradeEvaluationMethod.Percentage };
            var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = student.Id,
                TotalScore = 80m, GradePoint = 3.3m, IsPassed = true, PublishedAt = sheet.PublishedAt };
            db.AddRange(college, major, administrativeClass, studentUser, teacherUser, student, teacher,
                term, course, task, sheet, record);
            await db.SaveChangesAsync();
            return new Fixture(connection, db, student, studentUser, teacherUser, sheet, record);
        }

        private static ApplicationUser User(string name, string displayName) => new()
        {
            Id = Guid.NewGuid(), UserName = name, NormalizedUserName = name.ToUpperInvariant(),
            DisplayName = displayName, IsEnabled = true
        };

        private static ICurrentUserDataScope Scope(Guid userId, DataScope dataScope, string role) =>
            new FixedScope(new CurrentUserScope(userId, role, null, dataScope, new HashSet<string> { role }));

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class FixedScope(CurrentUserScope current) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = current;
    }
}
