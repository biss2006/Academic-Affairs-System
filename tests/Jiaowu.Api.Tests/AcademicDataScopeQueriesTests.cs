using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Modules.Evaluations.Contracts;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class AcademicDataScopeQueriesTests
{
    [Theory]
    [InlineData("SuperAdmin", DataScope.All, true, "A,B,C", "A,B,C", "A,B,C", "A,B")]
    [InlineData("CollegeAdmin", DataScope.College, true, "A", "A", "A,B", "A")]
    [InlineData("CollegeAdmin,Teacher", DataScope.College, true, "A", "A", "A,B", "A")]
    [InlineData("CollegeAdmin", DataScope.College, false, "", "", "", "")]
    [InlineData("Counselor", DataScope.Class, true, "A", "A,B", "", "A")]
    [InlineData("Counselor,Teacher", DataScope.Class, true, "A", "A,B", "B", "A")]
    [InlineData("Teacher", DataScope.Self, true, "B", "B", "B", "B")]
    [InlineData("Student", DataScope.Self, true, "A,B", "", "", "A")]
    [InlineData("Teacher,Student", DataScope.Self, true, "A,B", "B", "B", "A,B")]
    [InlineData("", DataScope.Self, true, "", "", "", "")]
    public async Task Queries_PreserveDomainBoundariesAndRolePrecedence(
        string roles, DataScope dataScope, bool hasCollege,
        string courses, string gradeTasks, string experimentTasks, string students)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (userId, collegeId) = await SeedAsync(db);
        var scope = new CurrentUserScope(userId, "Actor", hasCollege ? collegeId : null,
            dataScope, roles.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet());

        Assert.Equal(Codes(courses), await AcademicDataScopeQueries.ForCourseCatalog(db, scope)
            .OrderBy(x => x.Code).Select(x => x.Code).ToArrayAsync());
        Assert.Equal(Codes(gradeTasks), await AcademicDataScopeQueries.ForGradesAndAttendance(db, scope)
            .OrderBy(x => x.TaskNumber).Select(x => x.TaskNumber).ToArrayAsync());
        Assert.Equal(Codes(experimentTasks), await AcademicDataScopeQueries.ForExperiments(db, scope)
            .OrderBy(x => x.TaskNumber).Select(x => x.TaskNumber).ToArrayAsync());
        Assert.Equal(Codes(students), await AcademicDataScopeQueries.ForPersonnelStudents(db.Students, db, scope)
            .OrderBy(x => x.StudentNumber).Select(x => x.StudentNumber).ToArrayAsync());
        Assert.Empty(await AcademicDataScopeQueries.ForPersonnelStudents(
            db.Students.Where(x => x.StudentNumber == "C"), db, scope).ToArrayAsync());
    }

    [Theory]
    [InlineData(DataScope.All, "SuperAdmin")]
    [InlineData(DataScope.College, "CollegeAdmin")]
    [InlineData(DataScope.Class, "Counselor")]
    [InlineData(DataScope.Self, "Teacher,Student")]
    [InlineData(DataScope.Self, "")]
    public void Queries_TranslateWithMySqlProvider(DataScope dataScope, string roles)
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;User=__test__;Password=__not_used__;")
            .Options);
        var scope = new CurrentUserScope(Guid.NewGuid(), "Actor", Guid.NewGuid(), dataScope,
            roles.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet());

        Assert.Contains("SELECT", AcademicDataScopeQueries.ForCourseCatalog(db, scope).ToQueryString());
        Assert.Contains("SELECT", AcademicDataScopeQueries.ForGradesAndAttendance(db, scope).ToQueryString());
        Assert.Contains("SELECT", AcademicDataScopeQueries.ForExperiments(db, scope).ToQueryString());
        Assert.Contains("SELECT", AcademicDataScopeQueries.ForPersonnelStudents(db.Students, db, scope).ToQueryString());
    }

    private sealed class Actor(Guid userId, Guid? college, DataScope scope, string role) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(userId, null, college, scope, new HashSet<string> { role });
    }

    [Fact]
    public async Task Evaluations_RespectEnrollmentCollegeAndTeachingAssignments()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var (userId, collegeId) = await SeedAsync(db);
        var tasks = await db.TeachingTasks.ToDictionaryAsync(t => t.TaskNumber, t => t.Id);
        var term = await db.AcademicTerms.SingleAsync();
        EvaluationsController For(string role, DataScope scope, Guid? college = null) =>
            new(db, new Actor(userId, college, scope, role));
        var admin = For(SystemRoles.AcademicAdmin, DataScope.All);
        var student = For(SystemRoles.Student, DataScope.Self);
        var instructor = For(SystemRoles.Teacher, DataScope.Self);
        Assert.IsType<CreatedResult>(await admin.CreateSetup(new(term.Id, "Survey", null, null,
            [new("A", 50), new("B", 50)]), default));
        var setup = await db.EvaluationSetups.Include(x => x.Dimensions).SingleAsync();
        Assert.IsType<NoContentResult>(await admin.OpenSetup(setup.Id, default));
        var scores = setup.Dimensions.Select(d => new EvaluationScoreRequest(d.Id, 45)).ToArray();
        var request = new SubmitEvaluationRequest(setup.Id, scores);
        db.ChangeTracker.Clear();
        Assert.IsType<NotFoundResult>(await student.GetEvaluationForm(tasks["A"], default));
        Assert.IsType<NotFoundResult>(await student.SubmitEvaluation(tasks["A"], request, default));
        Assert.IsType<OkObjectResult>(await student.GetEvaluationForm(tasks["B"], default));
        Assert.IsType<OkObjectResult>(await student.SubmitEvaluation(tasks["B"], request, default));
        Assert.IsType<ConflictObjectResult>(await student.SubmitEvaluation(tasks["B"], request, default));
        async Task<int> Count(EvaluationsController controller)
        {
            var result = Assert.IsType<OkObjectResult>(await controller.GetSetupResults(setup.Id, default));
            return JsonSerializer.SerializeToElement(result.Value).GetProperty("TotalRecords").GetInt32();
        }

        Assert.Equal(0, await Count(For(SystemRoles.CollegeAdmin, DataScope.College, collegeId)));
        Assert.Equal(1, await Count(admin));
        Assert.Equal(0, await Count(instructor));
        Assert.IsType<NoContentResult>(await admin.CloseSetup(setup.Id, default));
        Assert.Equal(1, await Count(instructor));
        var closure = Assert.IsType<OkObjectResult>(await instructor.GetClosureTasks(term.Id, default));
        var ownTask = Assert.Single(JsonSerializer.SerializeToElement(closure.Value).EnumerateArray());
        Assert.Equal(tasks["B"], ownTask.GetProperty("Id").GetGuid());
        Assert.True(ownTask.GetProperty("IsMyTeaching").GetBoolean());
        Assert.IsType<NotFoundResult>(await instructor.CreateImprovementPlan(new(tasks["A"], "Problem", "Action", null), default));
        Assert.IsType<CreatedResult>(await instructor.CreateImprovementPlan(new(tasks["B"], "Problem", "Action", null), default));
        var plan = await db.TeachingImprovementPlans.SingleAsync();
        Assert.IsType<NoContentResult>(await instructor.CompleteImprovementPlan(plan.Id, default));
        Assert.IsType<NoContentResult>(await admin.ReviewImprovementPlan(plan.Id, new(true, "OK"), default));
        Assert.Equal(ImprovementPlanStatus.Reviewed, plan.Status);
    }

    private static string[] Codes(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private static async Task<(Guid UserId, Guid CollegeId)> SeedAsync(AppDbContext db)
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "actor", DisplayName = "Actor" };
        var ownCollege = new College { Code = "OWN", Name = "Own college" };
        var otherCollege = new College { Code = "OTHER", Name = "Other college" };
        var ownMajor = new Major { Code = "OWN", Name = "Own major", DegreeType = "Degree", CollegeId = ownCollege.Id };
        var otherMajor = new Major { Code = "OTHER", Name = "Other major", DegreeType = "Degree", CollegeId = otherCollege.Id };
        var ownClass = new AdministrativeClass
        {
            Code = "A", Name = "A", MajorId = ownMajor.Id, CounselorUserId = user.Id
        };
        var otherClass = new AdministrativeClass { Code = "B", Name = "B", MajorId = otherMajor.Id };
        var ownStudent = new Student
        {
            StudentNumber = "A", Name = "A", AdministrativeClassId = ownClass.Id, UserId = user.Id,
            EnrollmentDate = new DateOnly(2026, 9, 1)
        };
        var otherStudent = new Student
        {
            StudentNumber = "B", Name = "B", AdministrativeClassId = otherClass.Id,
            EnrollmentDate = new DateOnly(2026, 9, 1)
        };
        var teacher = new Teacher
        {
            TeacherNumber = "T", Name = "Teacher", CollegeId = ownCollege.Id, UserId = user.Id
        };
        var term = new AcademicTerm
        {
            Code = "TERM", Name = "Term", AcademicYear = "2026-2027", Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 31)
        };
        var courseA = new Course { Code = "A", Name = "A", CollegeId = ownCollege.Id };
        var courseB = new Course { Code = "B", Name = "B", CollegeId = otherCollege.Id };
        var courseC = new Course { Code = "C", Name = "C", CollegeId = otherCollege.Id };
        var taskA = new TeachingTask { TaskNumber = "A", Name = "A", CourseId = courseA.Id, AcademicTermId = term.Id };
        var taskB = new TeachingTask { TaskNumber = "B", Name = "B", CourseId = courseB.Id, AcademicTermId = term.Id };
        var taskC = new TeachingTask { TaskNumber = "C", Name = "C", CourseId = courseC.Id, AcademicTermId = term.Id };
        var round = new CourseSelectionRound
        {
            Name = "Round", AcademicTermId = term.Id, StartsAt = term.StartDate.ToDateTime(TimeOnly.MinValue),
            EndsAt = term.EndDate.ToDateTime(TimeOnly.MinValue)
        };
        var offering = new CourseSelectionOffering { CourseSelectionRoundId = round.Id, TeachingTaskId = taskB.Id };
        db.AddRange(user, ownCollege, otherCollege, ownMajor, otherMajor, ownClass, otherClass,
            ownStudent, otherStudent, teacher, term, courseA, courseB, courseC, taskA, taskB, taskC, round, offering,
            new TeachingTaskClass { TeachingTaskId = taskA.Id, AdministrativeClassId = ownClass.Id },
            new TeachingTaskClass { TeachingTaskId = taskB.Id, AdministrativeClassId = otherClass.Id },
            new TeachingTaskTeacher { TeachingTaskId = taskB.Id, TeacherId = teacher.Id },
            new CourseEnrollment { CourseSelectionOfferingId = offering.Id, StudentId = ownStudent.Id, Status = CourseEnrollmentStatus.Enrolled });
        await db.SaveChangesAsync();
        return (user.Id, ownCollege.Id);
    }
}
