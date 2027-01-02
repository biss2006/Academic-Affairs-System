using System.Globalization;
using ClosedXML.Excel;
using Jiaowu.Api.Modules.TeachingMonitoring.Contracts;
using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class TeachingMonitoringControllerTests
{
    [Fact]
    public async Task IssueNotesUpgradePreservesExistingTasksAndSupportsRepeatedStartup()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var db = fixture.Db;
        var taskId = await db.TeachingTasks.Select(x => x.Id).FirstAsync();
        await db.Database.ExecuteSqlRawAsync("DROP TABLE TeachingIssueNotes");
        var migrator = new DevelopmentSqliteMigrator(db,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();
        db.TeachingIssueNotes.Add(new TeachingIssueNote
        {
            TeachingTaskId = taskId, Kind = "Schedule", OperatorId = Guid.NewGuid(), Content = "existing"
        });
        await db.SaveChangesAsync();
        await migrator.MigrateAsync();
        Assert.Equal("existing", (await db.TeachingIssueNotes.AsNoTracking().SingleAsync()).Content);
        Assert.Equal(3, await db.TeachingTasks.CountAsync());
    }

    [Fact]
    public void IssueChecksTranslateWithMySql()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;").Options);
        var scope = new FixedScope(new CurrentUserScope(Guid.NewGuid(), null, null, DataScope.All,
            new HashSet<string> { SystemRoles.AcademicAdmin }));
        var access = new Jiaowu.Api.Modules.TeachingMonitoring.Application.MonitoringAccess(db, scope);
        var queries = new Jiaowu.Api.Modules.TeachingMonitoring.Application.Queries.MonitoringQueries(db, access);
        var sql = queries.Signals(Guid.NewGuid(), Guid.NewGuid(), "MON", true)
            .OrderBy(x => x.Priority).ThenBy(x => x.Kind).ThenBy(x => x.TaskId).Take(20).ToQueryString();
        Assert.Contains("UNION ALL", sql);
        Assert.Contains("CollegeId", sql);
        Assert.Contains("ExamSessions", sql);
        Assert.Contains("LIMIT", sql);
    }

    [Fact]
    public async Task EnrollmentChecksDistinguishRetakesQueuesAndCurrentStudentStatus()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var db = fixture.Db;
        var controller = new TeachingMonitoringController(db, fixture.CollegeScope);
        var task = await db.TeachingTasks.SingleAsync(x => x.TaskNumber == "MON-001");
        var students = await db.Students.OrderBy(x => x.StudentNumber).ToListAsync();
        var round = new CourseSelectionRound { Name = "Open", AcademicTermId = fixture.Term.Id, Status = CourseSelectionRoundStatus.Open };
        var offering = new CourseSelectionOffering { TeachingTaskId = task.Id, CourseSelectionRoundId = round.Id, Capacity = 1 };
        var retake = new CourseEnrollment { CourseSelectionOfferingId = offering.Id, StudentId = students[1].Id, EnrollmentType = EnrollmentType.Retake };
        db.AddRange(round, offering, retake,
            new CourseEnrollment { CourseSelectionOfferingId = offering.Id, StudentId = students[0].Id },
            new CourseEnrollment { CourseSelectionOfferingId = offering.Id, StudentId = students[2].Id, Status = CourseEnrollmentStatus.Waitlisted });
        await db.SaveChangesAsync();
        async Task<TeachingIssuePage> Read() => Assert.IsType<TeachingIssuePage>(Assert.IsType<OkObjectResult>(
            await controller.GetIssues(fixture.Term.Id)).Value);
        var initial = await Read();
        Assert.Equal(1, initial.Counts["Queue"]);
        Assert.DoesNotContain("Capacity", initial.Counts.Keys);
        retake.EnrollmentType = EnrollmentType.Normal;
        var term = await db.AcademicTerms.SingleAsync(x => x.Id == fixture.Term.Id);
        term.IsCurrent = true;
        students[1].Status = StudentStatus.Suspended;
        await db.SaveChangesAsync();
        var changed = await Read();
        Assert.Equal(1, changed.Counts["Capacity"]);
        Assert.Equal(1, changed.Counts["StudentStatus"]);
        round.Status = CourseSelectionRoundStatus.Closed;
        await db.SaveChangesAsync();
        Assert.DoesNotContain("Queue", (await Read()).Counts.Keys);
    }

    [Fact]
    public async Task ExamIssuesRequireSchoolManagerAndEnabledPlugin()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var db = fixture.Db;
        var task = await db.TeachingTasks.SingleAsync(x => x.TaskNumber == "MON-001");
        var plan = new ExamPlan { Name = "Final", AcademicTermId = fixture.Term.Id, Status = ExamPlanStatus.Published };
        db.AddRange(plan, new ExamSession { ExamPlanId = plan.Id, TeachingTaskId = task.Id, RequiredInvigilatorCount = 2 });
        await db.SaveChangesAsync();
        var plugins = new Jiaowu.Api.Infrastructure.Plugins.PluginRuntimeService(db, new());
        async Task<int> Count(ICurrentUserDataScope scope, string kind)
        {
            var controller = new TeachingMonitoringController(db, scope, plugins);
            return Assert.IsType<TeachingIssuePage>(Assert.IsType<OkObjectResult>(
                await controller.GetIssues(fixture.Term.Id, kind: kind)).Value).Total;
        }
        Assert.Equal(1, await Count(fixture.AllScope, "ExamRoom"));
        Assert.Equal(1, await Count(fixture.AllScope, "Invigilator"));
        Assert.Equal(0, await Count(fixture.CollegeScope, "Invigilator"));
        await plugins.SetEnabledAsync("mingxu.examinations", false, null);
        Assert.Equal(0, await Count(fixture.AllScope, "ExamRoom"));
    }

    [Fact]
    public async Task IssuesRespectScopeRecheckAndRetainFollowUp()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var db = fixture.Db;
        var own = new TeachingMonitoringController(db, fixture.CollegeScope);
        var all = new TeachingMonitoringController(db, fixture.AllScope,
            new Jiaowu.Api.Infrastructure.Plugins.PluginRuntimeService(db, new()));
        async Task<TeachingIssuePage> Read(TeachingMonitoringController controller, string? kind = null) =>
            Assert.IsType<TeachingIssuePage>(Assert.IsType<OkObjectResult>(
                await controller.GetIssues(fixture.Term.Id, kind: kind)).Value);
        var other = Assert.Single((await Read(all, "Teacher")).Items);
        Assert.Equal("MON-003", other.TaskNumber);
        Assert.Empty((await Read(own, "Teacher")).Items);
        var row = Assert.Single((await Read(own, "Schedule")).Items);
        Assert.Equal("MON-001", row.TaskNumber);
        Assert.Equal(2, row.Students);
        var note = new IssueNoteRequest(Guid.NewGuid(), "Schedule", "check timetable");
        Assert.IsType<NotFoundResult>(await own.RecordIssue(other.TaskId, note, default));
        Assert.IsType<NoContentResult>(await own.RecordIssue(row.TaskId, note, default));
        Assert.IsType<NoContentResult>(await own.RecordIssue(row.TaskId, note, default));
        Assert.Equal(1, await db.TeachingIssueNotes.CountAsync());
        Assert.NotNull(Assert.Single((await Read(own, "Schedule")).Items).LastFollowUp);
        await db.TeachingTasks.Where(x => x.Id == row.TaskId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SchedulingMode, TeachingTaskSchedulingMode.Flexible));
        Assert.Empty((await Read(own, "Schedule")).Items);
        Assert.IsType<NotFoundResult>(await own.RecordIssue(row.TaskId, note with { RequestId = Guid.NewGuid() }, default));
        var past = Assert.IsType<OkObjectResult>(await own.GetIssues(fixture.Term.Id, history: true));
        Assert.Contains("check timetable", JsonSerializer.Serialize(past.Value));
    }

    [Fact]
    public async Task Overview_AggregatesCourseAndExperimentProgress()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var controller = new TeachingMonitoringController(fixture.Db, fixture.AllScope);

        var result = Assert.IsType<OkObjectResult>(await controller.GetOverview(
            fixture.Term.Id,
            null,
            null,
            false,
            1,
            20,
            CancellationToken.None));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result.Value));
        var root = json.RootElement;
        var summary = root.GetProperty("Summary");

        Assert.Equal(3, summary.GetProperty("TotalTaskCount").GetInt32());
        var grade = summary.GetProperty("Grade");
        Assert.Equal(1, grade.GetProperty("PublishedCount").GetInt32());
        Assert.Equal(2, grade.GetProperty("MissingSheetCount").GetInt32());
        Assert.Equal(2, grade.GetProperty("RecordCount").GetInt32());
        Assert.Equal(1, grade.GetProperty("CompletedCount").GetInt32());
        Assert.Equal(50m, grade.GetProperty("CompletionRate").GetDecimal());

        var experiment = summary.GetProperty("Experiment");
        Assert.Equal(2, experiment.GetProperty("ProjectCount").GetInt32());
        Assert.Equal(1, experiment.GetProperty("SheetCount").GetInt32());
        Assert.Equal(1, experiment.GetProperty("MissingSheetCount").GetInt32());
        Assert.Equal(1, experiment.GetProperty("PendingReviewCount").GetInt32());
        Assert.Equal(1, experiment.GetProperty("CompletedCount").GetInt32());

        Assert.Equal(3, root.GetProperty("Total").GetInt32());
        var items = root.GetProperty("Items");
        var publishedTask = items.EnumerateArray().Single(item =>
            item.GetProperty("TaskNumber").GetString() == "MON-001");
        Assert.Equal(50m, publishedTask.GetProperty("Grade")
            .GetProperty("CompletionRate").GetDecimal());
        Assert.Equal(100m, publishedTask.GetProperty("Experiment")
            .GetProperty("CompletionRate").GetDecimal());
    }

    [Fact]
    public async Task Overview_EnforcesCollegeScopeAndAttentionDefinition()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var controller = new TeachingMonitoringController(fixture.Db, fixture.CollegeScope);
        fixture.Db.TeachingMonitoringSettings.Add(new TeachingMonitoringSetting
        {
            AcademicTermId = fixture.Term.Id,
            GradeDeadline = DateTime.UtcNow.AddDays(2),
            ExperimentGradeDeadline = DateTime.UtcNow.AddDays(2),
            ReminderCooldownHours = 24
        });
        await fixture.Db.SaveChangesAsync();

        var result = Assert.IsType<OkObjectResult>(await controller.GetOverview(
            fixture.Term.Id,
            null,
            null,
            true,
            1,
            20,
            CancellationToken.None));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result.Value));
        var root = json.RootElement;

        Assert.Equal(1, root.GetProperty("Total").GetInt32());
        var item = root.GetProperty("Items").EnumerateArray().Single();
        Assert.Equal("MON-002", item.GetProperty("TaskNumber").GetString());
        Assert.True(item.GetProperty("NeedsAttention").GetBoolean());
        Assert.Equal(fixture.FirstCollege.Id.ToString(),
            item.GetProperty("CollegeId").GetGuid().ToString());
    }

    [Fact]
    public async Task Overview_UsesConfiguredDeadlinesAndExplainsOverdueItems()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        fixture.Db.TeachingMonitoringSettings.Add(new TeachingMonitoringSetting
        {
            AcademicTermId = fixture.Term.Id,
            GradeDeadline = DateTime.UtcNow.AddDays(-2),
            ExperimentGradeDeadline = DateTime.UtcNow.AddDays(-1),
            ReminderCooldownHours = 12
        });
        await fixture.Db.SaveChangesAsync();
        var controller = new TeachingMonitoringController(fixture.Db, fixture.AllScope);

        var result = Assert.IsType<OkObjectResult>(await controller.GetOverview(
            fixture.Term.Id, null, "MON-002", true, 1, 20, CancellationToken.None));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result.Value));
        var item = json.RootElement.GetProperty("Items").EnumerateArray().Single();
        Assert.True(item.GetProperty("GradeOverdue").GetBoolean());
        Assert.Contains(item.GetProperty("AttentionReasons").EnumerateArray(),
            reason => reason.GetString()!.Contains("逾期", StringComparison.Ordinal));
        Assert.Equal(12, json.RootElement.GetProperty("Setting")
            .GetProperty("ReminderCooldownHours").GetInt32());
    }

    [Fact]
    public async Task Reminder_NotifiesAssignedTeacherAndEnforcesCooldown()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var controller = new TeachingMonitoringController(fixture.Db, fixture.AllScope);

        Assert.IsType<NoContentResult>(await controller.Remind(fixture.ActiveTask.Id,
            new TeachingMonitoringReminderRequest(TeachingMonitoringReminderKind.All, null),
            CancellationToken.None));
        Assert.Contains(fixture.Db.Notifications, x => x.UserId == fixture.TeacherUser.Id);

        var duplicate = await controller.Remind(fixture.ActiveTask.Id,
            new TeachingMonitoringReminderRequest(TeachingMonitoringReminderKind.All, null),
            CancellationToken.None);
        Assert.IsType<ConflictObjectResult>(duplicate);
    }

    [Fact]
    public async Task NotificationFailure_DoesNotStartCooldown()
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var controller = new TeachingMonitoringController(fixture.Db, fixture.AllScope);
        await fixture.Db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_notification BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'notification failure'); END;
            """);
        var request = new TeachingMonitoringReminderRequest(TeachingMonitoringReminderKind.All, null);
        await Assert.ThrowsAsync<DbUpdateException>(() => controller.Remind(fixture.ActiveTask.Id, request, default));
        Assert.False(await fixture.Db.TeachingMonitoringReminders.AnyAsync());
        Assert.False(await fixture.Db.Notifications.AnyAsync());
        await fixture.Db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_notification");
        Assert.IsType<NoContentResult>(await controller.Remind(fixture.ActiveTask.Id, request, default));
    }

    [Theory]
    [InlineData("zh-CN", "教学监测", "已发布")]
    [InlineData("en-US", "Teaching monitoring", "Published")]
    public async Task ExportAndOverview_IncludeOverdueLabsAndRespectTeacherAndCollegeFilters(
        string culture, string sheet, string published)
    {
        await using var fixture = await MonitoringFixture.CreateAsync();
        var controller = new TeachingMonitoringController(fixture.Db, fixture.CollegeScope);
        fixture.Db.TeachingMonitoringSettings.Add(new TeachingMonitoringSetting
        {
            AcademicTermId = fixture.Term.Id,
            GradeDeadline = DateTime.UtcNow.AddDays(2),
            ExperimentGradeDeadline = DateTime.UtcNow.AddDays(-2),
            ReminderCooldownHours = 24
        });
        await fixture.Db.SaveChangesAsync();
        var result = Assert.IsType<OkObjectResult>(await controller.GetOverview(
            fixture.Term.Id, keyword: "T-MON", attentionOnly: true));
        Assert.Equal(1, JsonSerializer.SerializeToElement(result.Value).GetProperty("Total").GetInt32());
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var file = Assert.IsType<FileContentResult>(await controller.Export(
                fixture.Term.Id, keyword: "T-MON", attentionOnly: true));
            using var stream = new MemoryStream(file.FileContents);
            using var workbook = new XLWorkbook(stream);
            var cells = workbook.Worksheet(sheet).CellsUsed().Select(c => c.GetString()).ToList();
            Assert.Contains("MON-001", cells);
            Assert.Contains(published, cells);
            Assert.DoesNotContain("MON-002", cells);
            Assert.DoesNotContain("MON-003", cells);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private sealed class MonitoringFixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;

        private MonitoringFixture(
            SqliteConnection connection,
            AppDbContext db,
            AcademicTerm term,
            College firstCollege,
            TeachingTask activeTask,
            ApplicationUser teacherUser)
        {
            this.connection = connection;
            Db = db;
            Term = term;
            FirstCollege = firstCollege;
            ActiveTask = activeTask;
            TeacherUser = teacherUser;
            AllScope = new FixedScope(new CurrentUserScope(
                Guid.NewGuid(), "校级管理员", null, DataScope.All,
                new HashSet<string> { SystemRoles.AcademicAdmin }));
            CollegeScope = new FixedScope(new CurrentUserScope(
                Guid.NewGuid(), "学院管理员", firstCollege.Id, DataScope.College,
                new HashSet<string> { SystemRoles.CollegeAdmin }));
        }

        public AppDbContext Db { get; }
        public AcademicTerm Term { get; }
        public College FirstCollege { get; }
        public TeachingTask ActiveTask { get; }
        public ApplicationUser TeacherUser { get; }
        public ICurrentUserDataScope AllScope { get; }
        public ICurrentUserDataScope CollegeScope { get; }

        public static async Task<MonitoringFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection).Options);
            await db.Database.EnsureCreatedAsync();

            var firstCollege = new College { Code = "C01", Name = "第一学院" };
            var secondCollege = new College { Code = "C02", Name = "第二学院" };
            var firstMajor = new Major
            {
                Code = "M01", Name = "第一专业", CollegeId = firstCollege.Id,
                DegreeType = "工学学士"
            };
            var secondMajor = new Major
            {
                Code = "M02", Name = "第二专业", CollegeId = secondCollege.Id,
                DegreeType = "理学学士"
            };
            var firstClass = new AdministrativeClass
            {
                Code = "C01-2026", Name = "第一班", MajorId = firstMajor.Id, Grade = 2026
            };
            var secondClass = new AdministrativeClass
            {
                Code = "C02-2026", Name = "第二班", MajorId = secondMajor.Id, Grade = 2026
            };
            var firstCourse = Course("COURSE-1", "课程一", firstCollege.Id);
            var secondCourse = Course("COURSE-2", "课程二", secondCollege.Id);
            var term = new AcademicTerm
            {
                Code = "2026-1", Name = "2026—2027 学年第一学期",
                AcademicYear = "2026-2027", Season = TermSeason.Autumn,
                StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 20)
            };
            var activeTask = Task("MON-001", TeachingTaskStatus.Published, term.Id, firstCourse.Id);
            var closedTask = Task("MON-002", TeachingTaskStatus.Closed, term.Id, firstCourse.Id);
            var otherCollegeTask = Task("MON-003", TeachingTaskStatus.Published, term.Id, secondCourse.Id);
            activeTask.Classes.Add(new TeachingTaskClass
            {
                TeachingTaskId = activeTask.Id, AdministrativeClassId = firstClass.Id
            });
            closedTask.Classes.Add(new TeachingTaskClass
            {
                TeachingTaskId = closedTask.Id, AdministrativeClassId = firstClass.Id
            });
            otherCollegeTask.Classes.Add(new TeachingTaskClass
            {
                TeachingTaskId = otherCollegeTask.Id, AdministrativeClassId = secondClass.Id
            });
            var firstStudent = Student("2026001", "学生一", firstClass.Id);
            var secondStudent = Student("2026002", "学生二", firstClass.Id);
            var otherStudent = Student("2026003", "学生三", secondClass.Id);
            var teacherUser = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = "T-MON", NormalizedUserName = "T-MON",
                DisplayName = "监测教师", IsEnabled = true
            };
            var teacher = new Teacher
            {
                TeacherNumber = "T-MON", Name = "监测教师", UserId = teacherUser.Id,
                CollegeId = firstCollege.Id, Status = TeacherStatus.Active
            };
            activeTask.Teachers.Add(new TeachingTaskTeacher
            {
                TeacherId = teacher.Id, IsPrimary = true
            });

            db.AddRange(firstCollege, secondCollege, firstMajor, secondMajor,
                firstClass, secondClass, firstCourse, secondCourse, term,
                activeTask, closedTask, otherCollegeTask,
                firstStudent, secondStudent, otherStudent, teacherUser, teacher);
            await db.SaveChangesAsync();

            db.GradeSheets.Add(new GradeSheet
            {
                TeachingTaskId = activeTask.Id,
                Status = GradeSheetStatus.Published,
                PublishedAt = DateTime.UtcNow,
                Records =
                [
                    new GradeRecord
                    {
                        StudentId = firstStudent.Id,
                        TotalScore = 85,
                        IsPassed = true
                    },
                    new GradeRecord { StudentId = secondStudent.Id }
                ]
            });
            var activeProject = Project("EXP-1", activeTask.Id, ExperimentProjectStatus.Published);
            var closedProject = Project("EXP-2", closedTask.Id, ExperimentProjectStatus.Closed);
            db.ExperimentProjects.AddRange(activeProject, closedProject);
            await db.SaveChangesAsync();
            db.ExperimentGradeSheets.Add(new ExperimentGradeSheet
            {
                ExperimentProjectId = activeProject.Id,
                Status = ExperimentGradeSheetStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                Records =
                [
                    new ExperimentGradeRecord
                    {
                        StudentId = firstStudent.Id,
                        ParticipationStatus = ExperimentParticipationStatus.Completed,
                        TotalScore = 90,
                        IsPassed = true
                    }
                ]
            });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            return new MonitoringFixture(connection, db, term, firstCollege, activeTask, teacherUser);
        }

        private static Course Course(string code, string name, Guid collegeId) => new()
        {
            Code = code, Name = name, CollegeId = collegeId, Credits = 2,
            TotalHours = 32, LectureHours = 24, PracticeHours = 8,
            Nature = CourseNature.MajorRequired,
            AssessmentMethod = AssessmentMethod.Examination
        };

        private static TeachingTask Task(
            string number, TeachingTaskStatus status, Guid termId, Guid courseId) => new()
        {
            TaskNumber = number, Name = $"{number} 教学班", Status = status,
            AcademicTermId = termId, CourseId = courseId, Capacity = 50
        };

        private static Student Student(string number, string name, Guid classId) => new()
        {
            StudentNumber = number, Name = name, AdministrativeClassId = classId,
            EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1),
            Status = StudentStatus.Active
        };

        private static ExperimentProject Project(
            string code, Guid taskId, ExperimentProjectStatus status) => new()
        {
            Code = code, Name = code, TeachingTaskId = taskId,
            ArrangementMode = ExperimentArrangementMode.Centralized,
            StartDate = new DateOnly(2026, 9, 1),
            EndDate = new DateOnly(2027, 1, 20), Status = status
        };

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
