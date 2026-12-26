using System.Security.Claims;
using Jiaowu.Api.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace Jiaowu.Api.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveMySqlAcceptanceCollection
{
    public const string Name = "Live MySQL acceptance";
}

[Collection(LiveMySqlAcceptanceCollection.Name)]
public sealed class LiveMySqlAcceptanceTests
{
    private const string ConnectionVariable = "JIAOWU_TEST_MYSQL";
    private const string RequiredVariable = "JIAOWU_REQUIRE_MYSQL_TESTS";

    [Fact]
    [Trait("Category", "LiveMySql")]
    public async Task Latest_migrations_apply_and_core_queries_run_on_disposable_database()
    {
        var verifyJobs = Environment.GetEnvironmentVariable("JIAOWU_REQUIRE_JOB_INFRASTRUCTURE") == "1";
        var sourceConnection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(sourceConnection))
        {
            Assert.False(verifyJobs, "JIAOWU_TEST_MYSQL is required for job infrastructure acceptance.");
            Assert.False(
                string.Equals(
                    Environment.GetEnvironmentVariable(RequiredVariable),
                    "1",
                    StringComparison.Ordinal),
                $"{ConnectionVariable} must be set when {RequiredVariable}=1.");
            return;
        }

        var databaseName = $"jiaowu_acceptance_{Guid.NewGuid():N}";
        Assert.Matches("^jiaowu_acceptance_[a-f0-9]{32}$", databaseName);

        var adminBuilder = new MySqlConnectionStringBuilder(sourceConnection)
        {
            Database = string.Empty,
            AllowUserVariables = true
        };
        var databaseBuilder = new MySqlConnectionStringBuilder(sourceConnection)
        {
            Database = databaseName,
            AllowUserVariables = true
        };

        await using var adminConnection = new MySqlConnection(adminBuilder.ConnectionString);
        await adminConnection.OpenAsync();
        await ExecuteAsync(
            adminConnection,
            $"CREATE DATABASE `{databaseName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;");

        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseMySQL(databaseBuilder.ConnectionString)
                .Options;

            await using (var db = new AppDbContext(options))
            {
                await db.Database.MigrateAsync();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());

                db.Colleges.Add(new College
                {
                    Code = "RC-ACCEPTANCE",
                    Name = "RC 验收学院"
                });
                await db.SaveChangesAsync();

                var college = await db.Colleges.SingleAsync(x => x.Code == "RC-ACCEPTANCE");
                var major = new Major { Code = "RC-MAJOR", Name = "验收专业", DegreeType = "本科", CollegeId = college.Id };
                var adminClass = new AdministrativeClass { Code = "RC-CLASS", Name = "验收班", Grade = 2026, MajorId = major.Id };
                var student = new Student { StudentNumber = "RC-STUDENT", Name = "验收学生", AdministrativeClassId = adminClass.Id, EnrollmentDate = new DateOnly(2026, 9, 1) };
                var term = new AcademicTerm { Code = "RC-TERM", Name = "验收学期", AcademicYear = "2026-2027", StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 31) };
                var course = new Course { Code = "RC-COURSE", Name = "原课程名称", CollegeId = college.Id, Credits = 3 };
                var task = new TeachingTask { TaskNumber = "RC-TASK", Name = "验收任务", CourseId = course.Id, AcademicTermId = term.Id, Status = TeachingTaskStatus.Published,
                    Classes = [new TeachingTaskClass { AdministrativeClassId = adminClass.Id }] };
                db.AddRange(major, adminClass, student, term, course, task, new TuitionTermSetting { AcademicTermId = term.Id, CreditUnitPrice = 100 });
                await db.SaveChangesAsync();
                var operatorId = Guid.NewGuid();
                var controller = new TuitionController(db)
                {
                    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, operatorId.ToString())], "test")) } }
                };
                Assert.IsType<OkObjectResult>(await controller.LockCredits(term.Id, default));
                course.Name = "更新后的课程名称";
                course.Credits = 4;
                await db.SaveChangesAsync();
                Assert.IsType<OkObjectResult>(await controller.LockCredits(term.Id, default));
                var bill = await db.TuitionBills.AsNoTracking().SingleAsync(x => x.StudentId == student.Id);
                Assert.Equal(4, bill.CreditCount);
                Assert.Equal(400, bill.CreditFee);
                var snapshots = await db.TuitionCreditSnapshots.AsNoTracking().Where(x => x.TuitionBillId == bill.Id).OrderBy(x => x.CalculatedAt).ToListAsync();
                Assert.Equal(2, snapshots.Count);
                Assert.Equal(3, snapshots[0].CreditCount);
                Assert.Equal(operatorId, snapshots[0].CalculatedByUserId);
                Assert.Equal("原课程名称", System.Text.Json.JsonDocument.Parse(snapshots[0].CoursesJson).RootElement[0].GetProperty("CourseName").GetString());
                Assert.Equal("更新后的课程名称", System.Text.Json.JsonDocument.Parse(snapshots[1].CoursesJson).RootElement[0].GetProperty("CourseName").GetString());
                Assert.Equal(snapshots[1].Id, bill.CurrentCreditSnapshotId);

                Assert.Equal(
                    "RC 验收学院",
                    await db.Colleges
                        .Where(x => x.Code == "RC-ACCEPTANCE")
                        .Select(x => x.Name)
                        .SingleAsync());
            }

            await using (var db = new AppDbContext(options))
            {
                await db.Database.MigrateAsync();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Equal(0, await db.GradeAppeals.CountAsync());
                Assert.Equal(0, await db.NotificationDeliveries.CountAsync());
                Assert.Equal(2, await db.TuitionCreditSnapshots.CountAsync());
                var collegeId = await db.Colleges.Where(x => x.Code == "RC-ACCEPTANCE").Select(x => x.Id).SingleAsync();
                db.Add(new Teacher { TeacherNumber = "RC-TEACHER", Name = "验收教师", CollegeId = collegeId });
                db.Add(new Classroom
                {
                    Code = "RC-ROOM",
                    Name = "验收教室",
                    Capacity = 80,
                    Building = new Building
                    {
                        Code = "RC-BUILDING",
                        Name = "验收教学楼",
                        Campus = new Campus { Code = "RC-CAMPUS", Name = "验收校区" }
                    }
                });
                await db.SaveChangesAsync();
                await ScheduleSettingsControllerTests.VerifyScheduleSettingsAsync(db);

                if (verifyJobs)
                    await LiveJobInfrastructure.VerifyAsync(db, databaseBuilder.ConnectionString);
            }
        }
        finally
        {
            MySqlConnection.ClearAllPools();
            await ExecuteAsync(adminConnection, $"DROP DATABASE IF EXISTS `{databaseName}`;");
        }
    }

    private static async Task ExecuteAsync(MySqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
