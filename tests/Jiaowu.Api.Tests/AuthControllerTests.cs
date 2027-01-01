using Jiaowu.Api.Modules.Identity.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using CaptchaKit.AspNetCore;

namespace Jiaowu.Api.Tests;

public sealed class AuthControllerTests
{
    [Fact]
    public async Task RetriableTransaction_WorksWithRetryingExecutionStrategy()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .ReplaceService<IExecutionStrategyFactory, RetryingExecutionStrategyFactory>()
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        Assert.True(db.Database.CreateExecutionStrategy().RetriesOnFailure);
        await db.ExecuteInRetriableTransactionAsync(
            async transaction =>
            {
                db.Colleges.Add(new College { Code = "TX", Name = "事务测试学院" });
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
            },
            CancellationToken.None);

        Assert.Equal(1, await db.Colleges.CountAsync());
    }

    [Fact]
    public void StudentActivationTicket_RejectsTamperingAndExpiredTickets()
    {
        var provider = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        var tickets = new StudentActivationTicketService(provider);
        var studentId = Guid.NewGuid();
        var valid = tickets.Create(studentId, 42);
        Assert.True(tickets.Matches(valid, studentId, 42));
        Assert.False(tickets.Matches(valid, studentId, 43));
        Assert.False(tickets.Matches(valid + "x", studentId, 42));
        var protector = provider.CreateProtector("Jiaowu.Auth.StudentActivation.v1").ToTimeLimitedDataProtector();
        var expired = protector.Protect($"{studentId:D}|42|nonce", DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.False(tickets.Matches(expired, studentId, 42));
    }

    [Fact]
    public async Task ActivateStudent_WorksWithRetryingExecutionStrategy()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDistributedMemoryCache();
        services.AddCaptchaKit();
        services.AddDbContext<AppDbContext>(options => options
            .UseSqlite(connection)
            .ReplaceService<IExecutionStrategyFactory, RetryingExecutionStrategyFactory>());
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
            Name = SystemRoles.Student,
            Description = "学生"
        })).Succeeded);

        var college = new College { Code = "CS", Name = "计算机学院" };
        var major = new Major
        {
            Code = "SE",
            Name = "软件工程",
            CollegeId = college.Id,
            DegreeType = "工学"
        };
        var administrativeClass = new AdministrativeClass
        {
            Code = "SE202601",
            Name = "软件工程 2026 级 1 班",
            MajorId = major.Id,
            Grade = 2026
        };
        var student = new Student
        {
            StudentNumber = "202601999",
            Name = "测试学生",
            AdministrativeClassId = administrativeClass.Id,
            EnrollmentYear = 2026,
            EnrollmentDate = new DateOnly(2026, 9, 1),
            Status = StudentStatus.Active
        };
        db.AddRange(college, major, administrativeClass, student);
        await db.SaveChangesAsync();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(db.Database.CreateExecutionStrategy().RetriesOnFailure);
        var activationTickets = new StudentActivationTicketService(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        var controller = new AuthController(
            db,
            userManager,
            new StubAuthSessionService(),
            new TwoFactorLoginTicketService(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()),
            activationTickets,
            scope.ServiceProvider.GetRequiredService<ICaptchaKitService>(),
            NoOpAppCache.Instance);
        var foreignIssuer = new StudentActivationTicketsController(db,
            new TestScope(new CurrentUserScope(Guid.NewGuid(), null, Guid.NewGuid(), DataScope.College, new HashSet<string> { SystemRoles.CollegeAdmin })),
            activationTickets);
        Assert.IsType<NotFoundResult>(await foreignIssuer.Create(student.Id, CancellationToken.None));
        var issuer = new StudentActivationTicketsController(db,
            new TestScope(new CurrentUserScope(Guid.NewGuid(), null, college.Id, DataScope.College, new HashSet<string> { SystemRoles.CollegeAdmin })),
            activationTickets)
        {
            ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() }
        };
        var issued = Assert.IsType<OkObjectResult>(await issuer.Create(student.Id, CancellationToken.None));
        var ticket = Assert.IsType<string>(issued.Value!.GetType().GetProperty("Ticket")!.GetValue(issued.Value));
        Assert.Equal("no-store", issuer.Response.Headers.CacheControl.ToString());
        var request = new StudentActivationRequest(
            student.Name,
            student.StudentNumber,
            college.Id,
            major.Id,
            administrativeClass.Grade,
            administrativeClass.Id,
            "Student@123",
            ticket);

        var invalid = await controller.ActivateStudent(request with { ActivationTicket = activationTickets.Create(Guid.NewGuid(), student.UpdatedAt.Ticks) }, CancellationToken.None);
        Assert.IsType<ObjectResult>(invalid);
        Assert.Null(await userManager.FindByNameAsync(student.StudentNumber));

        var result = await controller.ActivateStudent(request, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        var user = await userManager.FindByNameAsync(student.StudentNumber);
        Assert.NotNull(user);
        Assert.Equal(student.Name, user.DisplayName);
        Assert.Equal(college.Id, user.CollegeId);
        Assert.True(await userManager.IsInRoleAsync(user, SystemRoles.Student));
        await db.Entry(student).ReloadAsync();
        Assert.Equal(user.Id, student.UserId);
        var replay = await controller.ActivateStudent(request, CancellationToken.None);
        Assert.Equal(400, Assert.IsType<ObjectResult>(replay).StatusCode);
        Assert.IsType<ConflictObjectResult>(await issuer.Create(student.Id, CancellationToken.None));
    }

    private sealed record TestScope(CurrentUserScope Current) : ICurrentUserDataScope;

    private sealed class RetryingExecutionStrategyFactory(
        ExecutionStrategyDependencies dependencies) : IExecutionStrategyFactory
    {
        public IExecutionStrategy Create() => new TestRetryingExecutionStrategy(dependencies);
    }

    private sealed class TestRetryingExecutionStrategy(
        ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, 1, TimeSpan.Zero)
    {
        protected override bool ShouldRetryOn(Exception exception) => false;
    }

    private sealed class StubAuthSessionService : IAuthSessionService
    {
        public Task<AuthSessionResult> CreateAsync(
            ApplicationUser user,
            IEnumerable<string> roles,
            AuthenticationClientType clientType,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuthSessionResult(
                string.Empty,
                DateTime.UtcNow.AddMinutes(10),
                "test-refresh-token-value-with-sufficient-length",
                DateTime.UtcNow.AddMinutes(30),
                user,
                roles.ToList()));

        public Task<AuthSessionResult?> RefreshAsync(
            string refreshToken,
            CancellationToken cancellationToken = default) => Task.FromResult<AuthSessionResult?>(null);

        public Task RevokeAsync(
            string refreshToken,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
