using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Plugins;
using Jiaowu.Api.Modules.Warnings.Application.Commands;
using Jiaowu.Api.Modules.Warnings.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class WarningDetectionTests
{
    private static readonly DateTime Due = new(2027, 1, 3, 1, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void CandidateCursor_TranslatesWithMySqlProvider()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;User=__test__;Password=__not_used__;").Options);
        var rule = new WarningRule { Name = "Test", AcademicTermId = Guid.NewGuid(), Type = WarningType.LowGPA };
        var sql = new WarningDetection(db).Candidates(rule, Guid.NewGuid()).ToQueryString();
        Assert.Contains("NOT EXISTS", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Detection_VisitsFinalStudentAfterFullBatch()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Db;
        var groupId = await db.AdministrativeClasses.Select(c => c.Id).SingleAsync();
        db.Students.AddRange(Enumerable.Range(1, 499).Select(i => new Student
        {
            StudentNumber = $"EXTRA-{i}", Name = "Extra", AdministrativeClassId = groupId,
            EnrollmentDate = new DateOnly(2026, 9, 1)
        }));
        await db.SaveChangesAsync();
        var last = await db.Students.OrderByDescending(s => s.Id).Select(s => s.Id).FirstAsync();
        var sheet = await db.GradeSheets.SingleAsync();
        await db.GradeRecords.ExecuteDeleteAsync();
        db.GradeRecords.Add(new GradeRecord { GradeSheetId = sheet.Id, StudentId = last, IsPassed = false });
        await db.SaveChangesAsync();
        await new WarningDetection(db).RunDueAsync(new PluginRuntimeService(db, new BuiltInPluginCatalog()), Due, default);
        Assert.Equal(last, (await db.WarningRecords.SingleAsync()).StudentId);
    }

    [Fact]
    public async Task ScheduledAndManualDetection_ShareResultsWithoutDuplicateCasesOrNotifications()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Db;
        var detection = new WarningDetection(db);
        var runtime = new PluginRuntimeService(db, new BuiltInPluginCatalog());
        await detection.RunDueAsync(runtime, Due.AddMinutes(-1), default);
        Assert.Empty(await db.WarningRecords.ToListAsync());
        await detection.RunDueAsync(runtime, Due, default);
        await detection.RunDueAsync(runtime, Due.AddSeconds(20), default);
        var scheduled = Assert.Single(await db.WarningRecords.ToListAsync());
        Assert.Equal(WarningType.FailedCredits, scheduled.Type);
        Assert.Equal(Due, (await db.WarningRules.SingleAsync(x => x.AutoCheckEnabled)).LastCheckAt);

        var manual = await detection.DetectAsync(fixture.TermId, default);
        Assert.Equal(new DetectionSummary(4, 3, 3), manual);
        Assert.Equal(0, (await detection.DetectAsync(fixture.TermId, default)).Generated);
        Assert.Equal(4, await db.WarningRecords.CountAsync());
        Assert.Equal(4, await db.AcademicRiskCases.CountAsync());
        Assert.Equal(8, await db.Notifications.CountAsync());
        var messages = await db.Notifications.Include(n => n.Translations).ToListAsync();
        Assert.All(messages, n => Assert.Contains(n.Translations, t => t.Culture == "en-US" && t.Content != n.Content));
        Assert.Contains(messages, n => n.UserId == fixture.Student && n.Translations.Any(t => t.Content.Contains("Failed courses")));
        Assert.Contains(messages, n => n.UserId == fixture.Counselor && n.Translations.Any(t => t.Content.Contains("GPA")));
    }

    [Fact]
    public async Task DisabledPluginAndFailedNotification_DoNotConsumeScheduledRun()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Db;
        var detection = new WarningDetection(db);
        var runtime = new PluginRuntimeService(db, new BuiltInPluginCatalog());
        db.PluginInstallations.Add(new PluginInstallation
        {
            PluginId = "mingxu.student-services", InstalledVersion = "1.0.0", IsEnabled = false
        });
        await db.SaveChangesAsync();
        await detection.RunDueAsync(runtime, Due, default);
        Assert.Empty(await db.WarningRecords.ToListAsync());
        await db.PluginInstallations.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsEnabled, true));
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_warning BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'notification failure'); END;
            """);
        await Assert.ThrowsAsync<DbUpdateException>(() => detection.RunDueAsync(runtime, Due, default));
        Assert.Null((await db.WarningRules.SingleAsync(r => r.AutoCheckEnabled)).LastCheckAt);
        Assert.False(await db.WarningRecords.AnyAsync());
        Assert.False(await db.AcademicRiskCases.AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_warning");
        await detection.RunDueAsync(runtime, Due.AddSeconds(30), default);
        Assert.Equal(1, await db.WarningRecords.CountAsync());
    }

    [Fact]
    public async Task RiskNotes_AreVisibleToStudentAndAssignedCounselorOnlyWithinTheirScope()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Db;
        await new WarningDetection(db).DetectAsync(fixture.TermId, default);
        var item = await db.AcademicRiskCases.FirstAsync();
        WarningsController For(Guid userId, string role) => new(db, new Actor(userId, role));
        var assigned = For(fixture.Counselor, SystemRoles.Counselor);
        var other = For(Guid.NewGuid(), SystemRoles.Counselor);
        var body = new CreateAcademicRiskCaseEntryBody(AcademicRiskEntryType.Counseling, "Study plan", null);
        Assert.IsType<ForbidResult>(await other.AddRiskCaseEntry(item.Id, body, default));
        Assert.IsType<ForbidResult>(await other.GetRiskCase(item.Id, default));
        Assert.IsType<NoContentResult>(await assigned.AddRiskCaseEntry(item.Id, body, default));
        Assert.IsType<OkObjectResult>(await assigned.GetRiskCase(item.Id, default));
        Assert.IsType<OkObjectResult>(await For(Guid.NewGuid(), SystemRoles.AcademicAdmin).GetRiskCase(item.Id, default));
        async Task<List<AcademicRiskCaseStudentItem>> MyCases(Guid userId) =>
            Assert.IsType<List<AcademicRiskCaseStudentItem>>(Assert.IsType<OkObjectResult>(
                await For(userId, SystemRoles.Student).GetMyRiskCases(default)).Value);
        Assert.Empty(await MyCases(fixture.OtherStudent));
        var note = Assert.Single((await MyCases(fixture.Student)).SelectMany(c => c.Entries));
        Assert.Equal("Study plan", note.Content);
        Assert.Equal("Counselor A", note.RecordedByName);
    }

    private sealed class Actor(Guid id, string role) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(id, null, null,
            EffectiveDataScopeResolver.Resolve([role]), new HashSet<string> { role });
    }

    private sealed record Fixture(AppDbContext Db, Guid TermId, Guid Student, Guid OtherStudent, Guid Counselor)
        : IAsyncDisposable
    {
        public static async Task<Fixture> CreateAsync()
        {
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:").Options);
            await db.Database.OpenConnectionAsync();
            await db.Database.EnsureCreatedAsync();
            var term = new AcademicTerm
            {
                Code = "W", Name = "Term", AcademicYear = "2026-2027", Season = TermSeason.Autumn,
                StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 30)
            };
            var college = new College { Code = "C", Name = "College" };
            var major = new Major { Code = "M", Name = "Major", CollegeId = college.Id, DegreeType = "Degree" };
            var counselor = new ApplicationUser { Id = Guid.NewGuid(), UserName = "advisor", DisplayName = "Counselor A" };
            var group = new AdministrativeClass { Code = "A", Name = "Class", MajorId = major.Id, CounselorUserId = counselor.Id };
            var course = new Course { Code = "CS", Name = "Course", CollegeId = college.Id };
            var task = new TeachingTask { TaskNumber = "W1", Name = "Task", CourseId = course.Id, AcademicTermId = term.Id };
            var users = new[] { "first", "second" }.Select(name => new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = name, DisplayName = name
            }).ToArray();
            var students = users.Select((user, i) => new Student
            {
                StudentNumber = $"00{i}", Name = user.DisplayName, UserId = user.Id,
                AdministrativeClassId = group.Id, EnrollmentDate = term.StartDate
            }).ToArray();
            db.AddRange(term, college, major, counselor, group, course, task);
            db.AddRange(users);
            db.AddRange(students);
            db.GradeSheets.Add(new GradeSheet
            {
                TeachingTaskId = task.Id, Status = GradeSheetStatus.Published,
                Records = [new GradeRecord { StudentId = students[0].Id, IsPassed = false, TotalScore = 40, GradePoint = 0.5m }]
            });
            db.AttendanceSheets.Add(new AttendanceSheet
            {
                TeachingTaskId = task.Id, Name = "Attendance", Status = AttendanceSheetStatus.Submitted,
                Records = [new AttendanceRecord { StudentId = students[0].Id, Status = AttendanceStatus.Late }]
            });
            foreach (var type in Enum.GetValues<WarningType>())
                db.WarningRules.Add(new WarningRule
                {
                    AcademicTermId = term.Id, Name = type.ToString(), Type = type, Threshold = 1,
                    AutoCheckEnabled = type == WarningType.FailedCredits, CheckDayOfWeek = 7, CheckHour = 9, CheckMinute = 30
                });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            return new Fixture(db, term.Id, users[0].Id, users[1].Id, counselor.Id);
        }

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }
}
