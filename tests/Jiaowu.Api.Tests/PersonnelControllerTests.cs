using Jiaowu.Api.Modules.Personnel.Contracts;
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
using System.Globalization;
using System.Security.Claims;
using Jiaowu.Api.Infrastructure.Excel;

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
    public async Task English_teacher_template_rejects_a_cross_college_batch_without_leaving_pending_changes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var own = new College { Code = "C", Name = "本院" };
        db.AddRange(own, new College { Code = "D", Name = "外院" });
        await db.SaveChangesAsync();
        var excel = new PersonnelExcelController(db, new TestDataScope(own.Id), NoOpAppCache.Instance);
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new("en-US");
            var template = Assert.IsType<FileContentResult>(excel.DownloadTemplate("teachers"));
            using var input = new MemoryStream(template.FileContents);
            using var book = new XLWorkbook(input);
            var sheet = book.Worksheet("Personnel import");
            Assert.NotEmpty(sheet.DataValidations);
            for (int row = 2; row <= 3; row++)
            {
                sheet.Cell(row, 1).Value = $"00{row}";
                sheet.Cell(row, 2).Value = "Teacher";
                sheet.Cell(row, 3).Value = "Male";
                sheet.Cell(row, 4).Value = row == 2 ? "C" : "D";
                sheet.Cell(row, 6).Value = "Active";
                sheet.Cell(row, 7).Value = "2025-01-01";
                sheet.Cell(row, 8).Value = "Internal";
            }
            CultureInfo.CurrentUICulture = new("zh-CN");
            async Task<ActionResult?> Import(MemoryStream stream)
            {
                book.SaveAs(stream);
                stream.Position = 0;
                var file = new FormFile(stream, 0, stream.Length, "file", "teachers.xlsx");
                return (await excel.Import("teachers", file, default)).Result;
            }
            using var mixed = new MemoryStream();
            var failure = Assert.IsAssignableFrom<ObjectResult>(await Import(mixed));
            var details = Assert.IsType<ValidationProblemDetails>(failure.Value);
            Assert.Single(details.Errors["file"]);
            await db.SaveChangesAsync();
            Assert.Empty(await db.Teachers.AsNoTracking().ToListAsync());
            sheet.Row(3).Clear();
            using var valid = new MemoryStream();
            Assert.IsType<OkObjectResult>(await Import(valid));
            Assert.Equal("002", (await db.Teachers.AsNoTracking().SingleAsync()).TeacherNumber);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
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

        var account = new UsersController(db, userManager, roleManager, NoOpAppCache.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())], "test"))
                }
            }
        };
        var denied = await account.SetStatus(user.Id, new SetUserStatusRequest(false));
        Assert.IsAssignableFrom<ProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(denied).Value);
        Assert.True((await db.Users.AsNoTracking().SingleAsync()).IsEnabled);

        var excel = new UsersExcelController(db, userManager)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new("en-US");
            var template = Assert.IsType<FileContentResult>(excel.DownloadTemplate());
            using var templateStream = new MemoryStream(template.FileContents);
            using var templateBook = new XLWorkbook(templateStream);
            Assert.NotEmpty(templateBook.Worksheet(2).DataValidations);
            var file = Assert.IsType<FileContentResult>(await excel.Export(
                roleName: SystemRoles.Teacher, collegeId: college.Id, hasLoggedIn: false));
            using var input = new MemoryStream(file.FileContents);
            using var book = new XLWorkbook(input);
            var sheet = book.Worksheet(1);
            Assert.Equal("Username", sheet.Cell("A1").GetString());
            Assert.Equal(user.UserName, sheet.Cell("A2").GetString());
            Assert.True(sheet.Cell("C2").IsEmpty());
            Assert.Equal(SystemRoles.Teacher, sheet.Cell("F2").GetString());
            Assert.Equal("Enabled", sheet.Cell("G2").GetString());
            sheet.Cell("B2").Value = "Preview";
            using var data = new MemoryStream();
            book.SaveAs(data);
            data.Position = 0;
            CultureInfo.CurrentUICulture = new("zh-CN");
            var preview = await excel.Import(new FormFile(data, 0, data.Length, "file", "users.xlsx"), default, true);
            var imported = Assert.IsType<ExcelImportResult>(Assert.IsType<OkObjectResult>(preview.Result).Value);
            Assert.True(imported.Preview);
            Assert.Equal(1, imported.Updated);
            Assert.Equal(teacher.Name, (await db.Users.AsNoTracking().SingleAsync()).DisplayName);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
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
