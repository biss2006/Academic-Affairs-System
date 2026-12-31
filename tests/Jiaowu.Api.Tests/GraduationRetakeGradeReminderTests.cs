using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Modules.Grades.Application;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jiaowu.Api.Tests;

public sealed class GraduationRetakeGradeReminderTests
{
    [Fact]
    public async Task ScheduledReminderTargetsOnlyTeachersOfPendingGraduatingRetakesAndRetriesAtomically()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var now = new DateTimeOffset(2030, 5, 1, 0, 0, 0, TimeSpan.Zero);
        var localSendAt = new DateTimeOffset(2030, 5, 3, 9, 0, 0, TimeSpan.FromHours(8));
        var batch = new GraduationAuditBatch { Name = "2030届", EnrollmentYear = 2026, GraduationYear = 2030 };
        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major { Code = "SE", Name = "软件工程", CollegeId = college.Id, DegreeType = "工学" };
        var studentClass = new AdministrativeClass { Code = "SE26", Name = "软件工程 26 班", MajorId = major.Id, Grade = 2026 };
        var course = new Course { Code = "101", Name = "软件工程导论", CollegeId = college.Id };
        var term = new AcademicTerm
        {
            Code = "2030-2", Name = "2029–2030 第二学期", AcademicYear = "2029–2030",
            StartDate = new DateOnly(2030, 2, 1), EndDate = new DateOnly(2030, 7, 1)
        };
        var otherTerm = new AcademicTerm
        {
            Code = "2029-1", Name = "上一学期", AcademicYear = "2029–2030",
            StartDate = new DateOnly(2029, 9, 1), EndDate = new DateOnly(2030, 1, 1)
        };
        var round = new CourseSelectionRound { Name = "重修选课", AcademicTermId = term.Id };
        var secondRound = new CourseSelectionRound { Name = "补选", AcademicTermId = term.Id };
        var oldRound = new CourseSelectionRound { Name = "过去选课", AcademicTermId = otherTerm.Id };
        db.AddRange(batch, college, major, studentClass, course, term, otherTerm, round, secondRound, oldRound);
        var teacher = AddTeacher("T1");
        var coTeacher = AddTeacher("T2");
        var disabled = AddTeacher("T3", enabled: false);
        var unrelated = AddTeacher("T4");
        var noSheetTeacher = AddTeacher("T5");
        var task = AddTask("01", term, teacher, coTeacher, disabled);
        var noSheetTask = AddTask("02", term, noSheetTeacher);
        var unrelatedTask = AddTask("03", term, unrelated);
        var oldTask = AddTask("04", otherTerm, unrelated);
        var offering = AddOffering(task, round);
        var secondOffering = AddOffering(task, secondRound);
        var pending = AddStudent(offering, "001", "待录入甲");
        db.CourseEnrollments.Add(new CourseEnrollment { StudentId = pending.Id, CourseSelectionOfferingId = secondOffering.Id, EnrollmentType = EnrollmentType.Retake });
        var complete = AddStudent(offering, "002", "已录入乙");
        var deferred = AddStudent(offering, "003", "缓考丙");
        AddStudent(offering, "004", "非毕业年级丁", enrollmentYear: 2027);
        AddStudent(offering, "005", "已退选戊", status: CourseEnrollmentStatus.Withdrawn);
        AddStudent(offering, "006", "休学己", studentStatus: StudentStatus.Suspended);
        AddStudent(AddOffering(unrelatedTask, round), "007", "普通选课庚", type: EnrollmentType.Normal);
        AddStudent(AddOffering(noSheetTask, round), "008", "未建册辛");
        AddStudent(AddOffering(oldTask, oldRound), "009", "过去重修壬");
        var item = new GradeItem { Name = "实验", Weight = 20 };
        var sheet = new GradeSheet
        {
            TeachingTaskId = task.Id, RegularWeight = 20, FinalWeight = 60, Items = [item],
            Records =
            [
                new GradeRecord { StudentId = pending.Id, RegularScore = 80, FinalScore = 80, ItemScores = [new GradeItemScore { GradeItem = item }] },
                new GradeRecord { StudentId = complete.Id, RegularScore = 0, FinalScore = 0, ItemScores = [new GradeItemScore { GradeItem = item, Score = 0 }] },
                new GradeRecord { StudentId = deferred.Id, ExamStatus = GradeExamStatus.Deferred }
            ]
        };
        db.GradeSheets.Add(sheet);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new GraduationRetakeGradeRemindersController(db, new FixedTimeProvider(now));
        var request = new GraduationRetakeGradeReminderRequest(term.Id, localSendAt);
        var missing = Guid.NewGuid();
        Assert.IsType<NotFoundResult>(await controller.Get(missing, default));
        Assert.IsType<NotFoundResult>(await controller.Save(missing, request, default));
        Assert.IsType<NotFoundResult>(await controller.Cancel(missing, default));
        var pastTime = Assert.IsAssignableFrom<ObjectResult>(
            await controller.Save(batch.Id, request with { SendAt = now }, default));
        Assert.Equal(SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.FutureTimeRequired"),
            Assert.IsAssignableFrom<ProblemDetails>(pastTime.Value).Detail);
        var unknownTerm = Assert.IsAssignableFrom<ObjectResult>(
            await controller.Save(batch.Id, request with { AcademicTermId = missing }, default));
        Assert.Equal(SharedResourceText.Get("GraduationRetakeGradeReminders.Messages.ActiveTermRequired"),
            Assert.IsAssignableFrom<ProblemDetails>(unknownTerm.Value).Detail);
        Assert.Empty(await db.GraduationRetakeGradeReminders.ToListAsync());
        Assert.IsType<NoContentResult>(await controller.Save(batch.Id, request, default));
        Assert.IsType<NoContentResult>(await controller.Cancel(batch.Id, default));
        Assert.IsType<NoContentResult>(await controller.Get(batch.Id, default));
        Assert.IsType<NoContentResult>(await controller.Save(batch.Id, request, default));
        Assert.IsType<NoContentResult>(await controller.Save(batch.Id, request with { SendAt = localSendAt.AddMinutes(1) }, default));
        var sendAt = localSendAt.AddMinutes(1).UtcDateTime;
        var settings = Assert.IsType<OkObjectResult>(await controller.Get(batch.Id, default));
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(settings.Value);
        Assert.Equal(sendAt, payload.GetProperty("SendAt").GetDateTime());
        Assert.Equal(DateTimeKind.Utc, payload.GetProperty("SendAt").GetDateTime().Kind);
        var worker = new GraduationRetakeGradeReminderService(db, new GradeCorrectionPolicy(), NullLogger<GraduationRetakeGradeReminderService>.Instance);
        await worker.SendDueAsync(sendAt.AddSeconds(-1), default);
        Assert.Empty(await db.Notifications.ToListAsync());

        await db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER reject_reminder BEFORE INSERT ON Notifications BEGIN SELECT RAISE(ABORT, 'test failure'); END;");
        await worker.SendDueAsync(sendAt, default);
        Assert.Null((await db.GraduationRetakeGradeReminders.AsNoTracking().SingleAsync()).ProcessedAt);
        Assert.Empty(await db.Notifications.AsNoTracking().ToListAsync());
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_reminder;");

        await worker.SendDueAsync(sendAt.AddMinutes(2), default);
        await worker.SendDueAsync(sendAt.AddMinutes(3), default);
        var notifications = await db.Notifications.AsNoTracking().ToListAsync();
        Assert.Equal(3, notifications.Count);
        foreach (var notification in notifications.Where(x => x.LinkUrl == $"/grades?sheetId={sheet.Id}"))
        {
            Assert.Contains(notification.UserId, new[] { teacher.UserId!.Value, coTeacher.UserId!.Value });
            Assert.Equal(1, notification.Content.Split("待录入甲（001）").Length - 1);
            Assert.DoesNotContain("已录入乙", notification.Content);
            Assert.DoesNotContain("缓考丙", notification.Content);
            Assert.DoesNotContain("非毕业年级丁", notification.Content);
            Assert.DoesNotContain("已退选戊", notification.Content);
            Assert.DoesNotContain("休学己", notification.Content);
            Assert.DoesNotContain("未建册辛", notification.Content);
        }
        Assert.Equal(2, notifications.Count(x => x.LinkUrl == $"/grades?sheetId={sheet.Id}"));
        var noSheetNotice = Assert.Single(notifications, x => x.UserId == noSheetTeacher.UserId);
        Assert.Contains("未建册辛（008）", noSheetNotice.Content);
        Assert.Equal($"/grades?taskId={noSheetTask.Id}", noSheetNotice.LinkUrl);
        Assert.All(notifications, x => Assert.NotNull(x.ExternalDeliveryPlannedAt));
        Assert.Equal(3, (await db.GraduationRetakeGradeReminders.AsNoTracking().SingleAsync()).NotificationCount);
        Assert.IsType<ConflictObjectResult>(await controller.Save(batch.Id, request, default));
        Assert.IsType<ConflictObjectResult>(await controller.Cancel(batch.Id, default));

        Teacher AddTeacher(string number, bool enabled = true)
        {
            var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = number, DisplayName = number, IsEnabled = enabled };
            var teacherRecord = new Teacher { TeacherNumber = number, Name = number, CollegeId = college.Id, UserId = user.Id };
            db.AddRange(user, teacherRecord);
            return teacherRecord;
        }

        TeachingTask AddTask(string number, AcademicTerm selectedTerm, params Teacher[] teachers)
        {
            var teachingTask = new TeachingTask
            {
                TaskNumber = number, Name = number, CourseId = course.Id, AcademicTermId = selectedTerm.Id,
                Status = TeachingTaskStatus.Published,
                Teachers = teachers.Select(x => new TeachingTaskTeacher { TeacherId = x.Id }).ToList()
            };
            db.TeachingTasks.Add(teachingTask);
            return teachingTask;
        }

        CourseSelectionOffering AddOffering(TeachingTask teachingTask, CourseSelectionRound selectionRound)
        {
            var selection = new CourseSelectionOffering { TeachingTaskId = teachingTask.Id, CourseSelectionRoundId = selectionRound.Id };
            db.CourseSelectionOfferings.Add(selection);
            return selection;
        }

        Student AddStudent(CourseSelectionOffering selection, string number, string name, int enrollmentYear = 2026,
            CourseEnrollmentStatus status = CourseEnrollmentStatus.Enrolled, EnrollmentType type = EnrollmentType.Retake,
            StudentStatus studentStatus = StudentStatus.Active)
        {
            var student = new Student
            {
                StudentNumber = number, Name = name, EnrollmentYear = enrollmentYear,
                EnrollmentDate = new DateOnly(enrollmentYear, 9, 1), AdministrativeClassId = studentClass.Id, Status = studentStatus
            };
            db.Students.Add(student);
            db.CourseEnrollments.Add(new CourseEnrollment
            {
                StudentId = student.Id, CourseSelectionOfferingId = selection.Id, Status = status, EnrollmentType = type
            });
            return student;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
