using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Infrastructure.Exams;
using Microsoft.Extensions.Logging.Abstractions;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class MakeupExamWorkflowTests
{
    [Fact]
    public async Task DraftSessions_ValidateWholeBatchAndKeepEnrolledTeachingTask()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var seed = await ExamArrangementServiceTests.SeedBaseDataAsync(db, "PLAN");
        var eligibility = new MakeupExamEligibilityService(db);
        var manager = new MakeupExamsController(db, new Scope(SystemRoles.AcademicAdmin), eligibility);
        Assert.IsType<CreatedResult>(await manager.CreatePlan(new(seed.Term.Id, " Makeup ", null), default));
        var plan = await db.MakeupExamPlans.AsNoTracking().SingleAsync();
        Assert.Equal("Makeup", plan.Name);
        var student = new MakeupExamsController(db, new Scope(SystemRoles.Student), eligibility);
        Assert.IsType<NotFoundResult>(await student.GetPlan(plan.Id, default));
        var date = new DateOnly(2026, 12, 28);
        var batch = new CreateMakeupExamSessionsBatchRequest(
            [seed.FirstTask.Id, Guid.NewGuid()], date, 1, 2, null, null, 1, null);
        Assert.IsType<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(
            await manager.CreateSessionsBatch(plan.Id, batch, default)).Value);
        Assert.False(await db.MakeupExamSessions.AnyAsync());
        Assert.IsType<OkObjectResult>(await manager.CreateSessionsBatch(plan.Id,
            batch with { TeachingTaskIds = [seed.FirstTask.Id, seed.SecondTask.Id] }, default));
        Assert.Equal(2, await db.MakeupExamSessions.CountAsync());
        var session = await db.MakeupExamSessions.SingleAsync(x => x.TeachingTaskId == seed.FirstTask.Id);
        session.Enrollments.Add(new MakeupExamEnrollment
        {
            StudentId = await db.Students.Select(x => x.Id).FirstAsync(),
            Reason = MakeupReason.Absent
        });
        await db.SaveChangesAsync();
        var change = new CreateMakeupExamSessionRequest(seed.SameCourseTask.Id, null, date, 1, 2, null, null, 1, null, null);
        Assert.IsType<ConflictObjectResult>(await manager.UpdateSession(plan.Id, session.Id, change, default));
        Assert.Equal(seed.FirstTask.Id, (await db.MakeupExamSessions.SingleAsync(x => x.Id == session.Id)).TeachingTaskId);
        Assert.IsType<ConflictObjectResult>(await manager.Archive(plan.Id, default));
    }

    [Fact]
    public async Task Eligibility_UsesDeferredFirstExcludesCancelledAndValidatesEnrollmentAsABatch()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var seed = await ExamArrangementServiceTests.SeedBaseDataAsync(db, "ENROLL");
        var task = seed.FirstTask.Id;
        var students = await db.Students.OrderBy(x => x.StudentNumber).Select(x => x.Id).Take(4).ToListAsync();
        var sheet = new GradeSheet { TeachingTaskId = task };
        foreach (var studentId in students)
            sheet.Records.Add(new GradeRecord { StudentId = studentId, ExamStatus = GradeExamStatus.Absent });
        sheet.Records.ElementAt(2).ExamStatus = GradeExamStatus.Normal;
        sheet.Records.ElementAt(2).TotalScore = 45;
        var deferred = new DeferredExam
        {
            StudentId = students[0], TeachingTaskId = task, Status = ApprovalStatus.Approved, Reason = "Deferred"
        };
        db.AddRange(sheet, deferred, new ExamEligibilityDecision
        {
            TeachingTaskId = task, StudentId = students[3], Cancelled = true,
            ReviewedAt = DateTime.UtcNow, ReviewedByUserId = Guid.NewGuid()
        });
        var plan = new MakeupExamPlan { AcademicTermId = seed.Term.Id, Name = "Enrollment" };
        var session = new MakeupExamSession { TeachingTaskId = task };
        plan.Sessions.Add(session);
        db.MakeupExamPlans.Add(plan);
        await db.SaveChangesAsync();
        var eligibility = new MakeupExamEligibilityService(db);
        var manager = new MakeupExamsController(db, new Scope(SystemRoles.AcademicAdmin), eligibility);
        var candidates = await eligibility.GetEligibleStudentsAsync(task, default);
        Assert.Equal([MakeupReason.DeferredApproved, MakeupReason.Absent, MakeupReason.Failed],
            candidates.Select(x => x.Reason));
        Assert.IsType<ConflictObjectResult>(await manager.EnrollStudents(session.Id, new(students), default));
        Assert.False(await db.MakeupExamEnrollments.AnyAsync());
        Assert.IsType<NoContentResult>(await manager.EnrollStudents(session.Id, new(students.Take(3).ToArray()), default));
        Assert.Empty(await eligibility.GetEligibleStudentsAsync(task, default));
        var enrollment = await db.MakeupExamEnrollments.SingleAsync(x => x.StudentId == students[0]);
        Assert.Equal(deferred.Id, enrollment.SourceDeferredExamId);
        Assert.Equal(sheet.Records.First().Id, enrollment.SourceGradeRecordId);
        Assert.IsType<NoContentResult>(await manager.RemoveEnrollment(session.Id, students[0], default));
        Assert.Equal(students[0], Assert.Single(await eligibility.GetEligibleStudentsAsync(task, default)).StudentId);
    }

    [Fact]
    public async Task ScoreBatch_RejectsWrongSourceAndUnauthorizedOrInvalidRowsBeforeUpdatingGrades()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var seed = await ExamArrangementServiceTests.SeedBaseDataAsync(db, "SCORE");
        var students = await db.Students.OrderBy(x => x.StudentNumber).Select(x => x.Id).Take(2).ToListAsync();
        var first = new GradeRecord { StudentId = students[0], TotalScore = 42 };
        var second = new GradeRecord { StudentId = students[1], TotalScore = 48 };
        var sheet = new GradeSheet
        {
            TeachingTaskId = seed.FirstTask.Id, Records = [first, second], EvaluationMethod = GradeEvaluationMethod.LetterGrade
        };
        var unrelated = new GradeRecord { StudentId = students[1], TotalScore = 81 };
        var other = new GradeSheet { TeachingTaskId = seed.SecondTask.Id, Records = [unrelated] };
        var session = new MakeupExamSession
        {
            TeachingTaskId = seed.FirstTask.Id,
            Enrollments =
            [
                new MakeupExamEnrollment { StudentId = students[0], SourceGradeRecordId = first.Id, Reason = MakeupReason.Failed },
                new MakeupExamEnrollment { StudentId = students[1], SourceGradeRecordId = unrelated.Id, Reason = MakeupReason.Failed }
            ]
        };
        var plan = new MakeupExamPlan
        {
            Name = "Scores", AcademicTermId = seed.Term.Id, Status = MakeupExamPlanStatus.Published, Sessions = [session]
        };
        db.AddRange(plan, sheet, other);
        await db.SaveChangesAsync();
        var eligibility = new MakeupExamEligibilityService(db);
        var manager = new MakeupExamsController(db, new Scope(SystemRoles.AcademicAdmin), eligibility);
        var stranger = new MakeupExamsController(db, new Scope(SystemRoles.Teacher), eligibility);
        List<RecordMakeupScoreRequest> scores = [new(students[0], 94), new(students[1], 51)];
        Assert.IsType<ForbidResult>(await stranger.RecordScores(session.Id, scores, default));
        Assert.IsType<ConflictObjectResult>(await manager.RecordScores(session.Id,
            [scores[0], new(Guid.NewGuid(), 80)], default));
        Assert.IsType<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(
            await manager.RecordScores(session.Id, [scores[0], scores[0]], default)).Value);
        Assert.IsType<ConflictObjectResult>(await manager.RecordScores(session.Id, scores, default));
        Assert.False(await db.MakeupExamEnrollments.AnyAsync(x => x.MakeupScore != null));
        Assert.Equal(42, (await db.GradeRecords.SingleAsync(x => x.Id == first.Id)).TotalScore);
        var link = await db.MakeupExamEnrollments.SingleAsync(x => x.StudentId == students[1]);
        link.SourceGradeRecordId = first.Id;
        await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await manager.RecordScores(session.Id, scores, default));
        link = await db.MakeupExamEnrollments.SingleAsync(x => x.StudentId == students[1]);
        link.SourceGradeRecordId = second.Id;
        db.ExamEligibilityDecisions.Add(new ExamEligibilityDecision
        {
            TeachingTaskId = seed.FirstTask.Id, StudentId = students[1], Cancelled = true,
            ReviewedAt = DateTime.UtcNow, ReviewedByUserId = Guid.NewGuid()
        });
        await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await manager.RecordScores(session.Id, scores, default));
        Assert.False(await db.MakeupExamEnrollments.AnyAsync(x => x.MakeupScore != null));
        db.ExamEligibilityDecisions.Remove(await db.ExamEligibilityDecisions.SingleAsync());
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TRIGGER RejectGrade BEFORE UPDATE ON GradeRecords
            BEGIN SELECT RAISE(ABORT, 'grade update failed'); END;
            """);
        Assert.IsType<ConflictObjectResult>(await manager.RecordScores(session.Id, scores, default));
        Assert.False(await db.MakeupExamEnrollments.AnyAsync(x => x.MakeupScore != null));
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectGrade");
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new("en-US");
            Assert.IsType<NoContentResult>(await manager.RecordScores(session.Id, scores, default));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = culture;
        }
        var results = await db.GradeRecords.AsNoTracking().ToDictionaryAsync(x => x.Id);
        Assert.StartsWith("Makeup exam passed", results[first.Id].Notes);
        Assert.StartsWith("Makeup exam failed", results[second.Id].Notes);
        Assert.Equal(60, results[first.Id].TotalScore);
        Assert.Equal(GradeResult.D, results[first.Id].Result);
        Assert.True(results[first.Id].IsPassed);
        Assert.Equal(51, results[second.Id].TotalScore);
        Assert.Equal(GradeResult.E, results[second.Id].Result);
        Assert.False(results[second.Id].IsPassed);
        Assert.Equal(81, results[unrelated.Id].TotalScore);
        Assert.Equal(94, (await db.MakeupExamEnrollments.SingleAsync(x => x.StudentId == students[0])).MakeupScore);
    }

    [Fact]
    public async Task AutoGeneration_AtomicRetryAndNonOverlappingPeriods()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var seed = await ExamArrangementServiceTests.SeedBaseDataAsync(db, "AUTO");
        var user = ScheduleJobManager.Add(db);
        var student = await db.Students.Select(x => x.Id).FirstAsync();
        foreach (var task in new[] { seed.FirstTask, seed.SecondTask })
            db.GradeSheets.Add(new GradeSheet
            {
                TeachingTaskId = task.Id, Records = [new GradeRecord { StudentId = student, TotalScore = 45 }]
            });
        db.ScheduleTimeSlots.Add(new ScheduleTimeSlot
        {
            AcademicTermId = seed.Term.Id, PeriodNumber = 3, Name = "Third",
            StartsAt = new TimeOnly(10, 0), EndsAt = new TimeOnly(10, 50)
        });
        var plan = new MakeupExamPlan { AcademicTermId = seed.Term.Id, Name = "Auto" };
        db.Add(plan);
        await db.SaveChangesAsync();
        var service = new MakeupExamEligibilityService(db);
        var controller = new MakeupExamsController(db, new Scope(SystemRoles.AcademicAdmin, user), service);
        Assert.IsType<AcceptedAtActionResult>(await controller.AutoCreate(plan.Id, default));
        Assert.IsType<OkObjectResult>(await controller.AutoCreate(plan.Id, default));
        Assert.IsType<ConflictObjectResult>(await controller.Publish(plan.Id, default));
        Assert.Single(await db.BackgroundJobOutboxMessages.ToListAsync());
        var job = await db.MakeupExamAutoJobs.SingleAsync();
        Assert.Equal(user, job.RequestedByUserId);
        var processor = new MakeupExamAutoJobProcessor(db, service);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TRIGGER RejectAuto BEFORE UPDATE ON MakeupExamAutoJobs
            WHEN NEW.CompletedAt IS NOT NULL BEGIN SELECT RAISE(ABORT, 'failed'); END;
            """);
        await Assert.ThrowsAsync<DbUpdateException>(() => processor.ProcessAsync(job.Id, default));
        Assert.False(await db.MakeupExamSessions.AnyAsync());
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectAuto");
        await processor.ProcessAsync(job.Id, default);
        await processor.ProcessAsync(job.Id, default);
        var sessions = await db.MakeupExamSessions.OrderBy(x => x.StartsAt).ToListAsync();
        Assert.Equal(2, sessions.Count);
        Assert.True(sessions[0].EndsAt <= sessions[1].StartsAt);
        Assert.Equal(2, await db.MakeupExamEnrollments.CountAsync());
        Assert.Equal(MakeupExamAutoJobStatus.Succeeded, (await db.MakeupExamAutoJobs.SingleAsync()).Status);
        Assert.IsType<OkObjectResult>(await controller.GetAutoJob(job.Id, default));
        Assert.IsType<AcceptedAtActionResult>(await controller.AutoCreate(plan.Id, default));
        await db.UserRoles.Where(x => x.UserId == user).ExecuteDeleteAsync();
        var retry = await db.MakeupExamAutoJobs.SingleAsync(x => x.Id != job.Id);
        await processor.ProcessAsync(retry.Id, default);
        Assert.Contains("exam management access", (await db.MakeupExamAutoJobs.SingleAsync(x => x.Id == retry.Id)).ErrorMessage);
    }

    [Fact]
    public async Task AutoGeneration_UpgradePreservesLegacyJobButDoesNotRunWithoutRequester()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var seed = await ExamArrangementServiceTests.SeedBaseDataAsync(db, "UPGRADE");
        var job = new MakeupExamAutoJob
        {
            MakeupExamPlan = new MakeupExamPlan { AcademicTermId = seed.Term.Id, Name = "Legacy" }
        };
        db.Add(job);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE MakeupExamAutoJobs DROP COLUMN RequestedByUserId");
        var migrator = new DevelopmentSqliteMigrator(db, NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();
        await migrator.MigrateAsync();
        Assert.Null((await db.MakeupExamAutoJobs.SingleAsync()).RequestedByUserId);
        await new MakeupExamAutoJobProcessor(db, new MakeupExamEligibilityService(db)).ProcessAsync(job.Id, default);
        Assert.Equal(MakeupExamAutoJobStatus.Failed, (await db.MakeupExamAutoJobs.SingleAsync()).Status);
        Assert.False(await db.MakeupExamSessions.AnyAsync());
    }

    private sealed class Scope(string role, Guid? userId = null) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(userId ?? Guid.NewGuid(), "User", null, DataScope.All, new HashSet<string> { role });
    }
}
