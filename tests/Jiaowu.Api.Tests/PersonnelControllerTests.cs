using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ClosedXML.Excel;

namespace Jiaowu.Api.Tests;

public sealed class PersonnelControllerTests
{
    [Fact]
    public async Task Student_update_rejects_status_or_class_changes_without_altering_other_fields()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var college = new College { Code = "C", Name = "学院" };
        var major = new Major { Code = "M", Name = "专业", CollegeId = college.Id, DegreeType = "工学" };
        var studentClass = new AdministrativeClass { Code = "M26", Name = "班级", Grade = 2026, MajorId = major.Id };
        var student = new Student { StudentNumber = "2026001", Name = "原名", EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1), AdministrativeClassId = studentClass.Id };
        db.AddRange(college, major, studentClass, student);
        await db.SaveChangesAsync();
        var controller = new PersonnelController(db, new TestDataScope(college.Id), null!, NoOpAppCache.Instance);
        var request = new StudentRequest(student.StudentNumber, "新名", Gender.Unknown, studentClass.Id,
            2026, student.EnrollmentDate, StudentStatus.Suspended, null, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
        Assert.IsType<ConflictObjectResult>(await controller.UpdateStudent(student.Id, request, CancellationToken.None));
        Assert.Equal("原名", (await db.Students.FindAsync(student.Id))!.Name);
        Assert.Equal(StudentStatus.Active, student.Status);
    }

    [Fact]
    public async Task Student_import_rejects_status_changes_and_rolls_back_the_whole_batch()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var college = new College { Code = "C", Name = "学院" };
        var major = new Major { Code = "M", Name = "专业", CollegeId = college.Id, DegreeType = "工学" };
        var studentClass = new AdministrativeClass { Code = "M26", Name = "班级", Grade = 2026, MajorId = major.Id };
        var student = new Student { StudentNumber = "2026001", Name = "原名", EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1), AdministrativeClassId = studentClass.Id };
        db.AddRange(college, major, studentClass, student);
        await db.SaveChangesAsync();
        var controller = new PersonnelExcelController(db, new TestDataScope(college.Id), NoOpAppCache.Instance);
        var template = Assert.IsType<FileContentResult>(controller.DownloadTemplate("students"));
        using var workbook = new XLWorkbook(new MemoryStream(template.FileContents));
        var sheet = workbook.Worksheets.First(x => x.Name != "填写说明");
        var rows = new[] { new[] { "2026001", "新名", "男", "M26", "2026", "2026-09-01", "休学" },
            new[] { "2026002", "新学生", "男", "M26", "2026", "2026-09-01", "在籍" } };
        for (var row = 0; row < rows.Length; row++)
            for (var column = 0; column < rows[row].Length; column++)
                sheet.Cell(row + 2, column + 1).Value = rows[row][column];
        await using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        var response = await controller.Import("students", new FormFile(stream, 0, stream.Length, "file", "students.xlsx"), CancellationToken.None);
        Assert.IsType<ValidationProblemDetails>(Assert.IsType<ObjectResult>(response.Result).Value);
        db.ChangeTracker.Clear();
        var saved = Assert.Single(await db.Students.AsNoTracking().ToListAsync());
        Assert.Equal("原名", saved.Name);
        Assert.Equal(StudentStatus.Active, saved.Status);
    }

    [Fact]
    public async Task ActivateTeacherAccount_CreatesAndLinksTeacherLogin()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connection));
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<ApplicationRole>>();
        Assert.True((await roleManager.CreateAsync(new ApplicationRole
        {
            Name = SystemRoles.Teacher,
            Description = "教师"
        })).Succeeded);

        var college = new College { Code = "CS", Name = "计算机学院" };
        var teacher = new Teacher
        {
            TeacherNumber = "T2026999",
            Name = "测试教师",
            CollegeId = college.Id,
            Status = TeacherStatus.Active
        };
        db.AddRange(college, teacher);
        await db.SaveChangesAsync();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var controller = new PersonnelController(
            db,
            new TestDataScope(college.Id),
            userManager,
            NoOpAppCache.Instance);

        var result = await controller.ActivateTeacherAccount(
            teacher.Id,
            new TeacherAccountActivationRequest("Teacher@123"),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var user = await userManager.FindByNameAsync(teacher.TeacherNumber);
        Assert.NotNull(user);
        Assert.Equal(teacher.Name, user.DisplayName);
        Assert.Equal(teacher.CollegeId, user.CollegeId);
        Assert.True(await userManager.IsInRoleAsync(user, SystemRoles.Teacher));
        db.ChangeTracker.Clear();
        var linkedTeacher = await db.Teachers.SingleAsync(x => x.Id == teacher.Id);
        Assert.Equal(user.Id, linkedTeacher.UserId);
    }

    private sealed class TestDataScope(Guid collegeId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(),
            "测试管理员",
            collegeId,
            DataScope.College,
            new HashSet<string>([SystemRoles.CollegeAdmin]));
    }
}
