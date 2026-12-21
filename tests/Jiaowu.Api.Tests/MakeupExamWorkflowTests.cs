using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Exams;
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

    private sealed class Scope(string role) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(Guid.NewGuid(), "User", null, DataScope.All, new HashSet<string> { role });
    }
}
