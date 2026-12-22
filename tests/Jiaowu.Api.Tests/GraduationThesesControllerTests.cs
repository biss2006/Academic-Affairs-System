using Jiaowu.Api.Modules.Theses.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jiaowu.Api.Tests;

public sealed partial class GraduationThesesControllerTests
{
    [Fact]
    public async Task CollegeImportsAndAssigns_StudentResubmits_OnlyAssignedTeacherCanReview()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("""
            DROP TABLE ThesisFinalSubmissions;
            DROP TABLE ThesisDefenseRounds;
            DROP TABLE ThesisDefensePanelMembers;
            DROP TABLE ThesisDefensePanels;
            DROP TABLE ThesisManuscripts;
            DROP TABLE ThesisAssignmentChanges;
            DROP TABLE ThesisProposalSubmissions;
            DROP TABLE GraduationThesisProjects;
            DROP TABLE GraduationThesisBatches;
            """);
        var migrator = new DevelopmentSqliteMigrator(db, NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();
        await migrator.MigrateAsync();

        var college = new College { Code = "CS", Name = "Computer science" };
        var otherCollege = new College { Code = "AR", Name = "Architecture" };
        var major = new Major { Code = "SE", Name = "Engineering", CollegeId = college.Id, DegreeType = "Engineering" };
        var studentClass = new AdministrativeClass { Code = "SE1", Name = "Class 1", MajorId = major.Id, Grade = 2027 };
        var term = new AcademicTerm
        {
            Code = "2031-2", Name = "Spring", AcademicYear = "2030–2031",
            StartDate = new DateOnly(2031, 2, 1), EndDate = new DateOnly(2031, 7, 1)
        };
        var studentUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "student", DisplayName = "Student" };
        var teacherUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "teacher", DisplayName = "Teacher" };
        var teacherRole = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.Teacher };
        var advisor = new Teacher { TeacherNumber = "T1", Name = "Advisor", CollegeId = college.Id, UserId = teacherUser.Id };
        var student = new Student
        {
            StudentNumber = "S001", Name = "Student", EnrollmentYear = 2027,
            EnrollmentDate = new DateOnly(2027, 9, 1), AdministrativeClassId = studentClass.Id, UserId = studentUser.Id
        };
        db.AddRange(college, otherCollege, major, studentClass, term, studentUser, teacherUser, advisor, student, teacherRole,
            new IdentityUserRole<Guid> { UserId = teacherUser.Id, RoleId = teacherRole.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var attachmentFolder = Directory.CreateTempSubdirectory("jiaowu-thesis-test-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Attachments:LocalPath"] = attachmentFolder.FullName }).Build();
            var manager = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, DataScope.College, college.Id);
            var otherManager = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, DataScope.College, otherCollege.Id);
            var studentController = Controller(studentUser.Id, SystemRoles.Student);
            var advisorController = Controller(teacherUser.Id, SystemRoles.Teacher);
            var unrelatedTeacher = Controller(Guid.NewGuid(), SystemRoles.Teacher);
            var deadline = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5));
            var request = new ThesisBatchCreate("Thesis 2031", 2031, college.Id, term.Id, deadline);
            Assert.IsType<ForbidResult>(await otherManager.CreateBatch(request, default));
            Assert.IsType<OkObjectResult>(await manager.CreateBatch(request, default));
            Assert.IsType<ConflictObjectResult>(await manager.CreateBatch(request, default));
            var batch = await db.GraduationThesisBatches.AsNoTracking().SingleAsync();

            var result = Assert.IsType<OkObjectResult>(await manager.ImportStudents(batch.Id,
                new ThesisStudentImport(["s001", "NO MATCH", "S001"]), default));
            Assert.Equal(new[] { "Imported", "NotFound", "DuplicateInput" },
                Assert.IsType<List<ThesisImportRow>>(result.Value).Select(x => x.Status));
            Assert.IsType<NotFoundResult>(await otherManager.ImportStudents(batch.Id, new ThesisStudentImport(["S001"]), default));
            var imported = await db.GraduationThesisProjects.AsNoTracking().SingleAsync();
            Assert.IsType<NotFoundResult>(await studentController.Project(imported.Id, default));

            Assert.IsType<OkObjectResult>(await manager.Advisors(batch.Id, "T1", default));
            Assert.IsType<NoContentResult>(await manager.Assign(imported.Id,
                new ThesisAssignment("First title", advisor.Id, imported.Revision, null), default));
            var current = await GetProject();
            Assert.IsType<BadRequestObjectResult>(await manager.Assign(current.Id,
                new ThesisAssignment("Revised title", advisor.Id, current.Revision, null), default));
            Assert.IsType<NoContentResult>(await manager.Assign(current.Id,
                new ThesisAssignment("Revised title", advisor.Id, current.Revision, "Topic narrowed"), default));
            Assert.Equal(2, await db.ThesisAssignmentChanges.CountAsync());

            batch = await db.GraduationThesisBatches.AsNoTracking().SingleAsync();
            Assert.IsType<NoContentResult>(await manager.OpenBatch(batch.Id, new ThesisRevision(batch.Revision), default));
            Assert.IsType<OkObjectResult>(await studentController.Project(imported.Id, default));
            Assert.IsType<NotFoundResult>(await otherManager.Project(imported.Id, default));
            current = await GetProject();

            const string firstFile = "%PDF-1.7 first";
            Assert.IsType<BadRequestObjectResult>(await studentController.Submit(current.Id,
                new ThesisProposalCreate { Revision = current.Revision }, default));
            Assert.IsType<OkObjectResult>(await studentController.Submit(current.Id,
                Proposal(current.Revision, firstFile), default));
            Assert.IsType<ConflictObjectResult>(await studentController.Submit(current.Id,
                Proposal(current.Revision, firstFile), default));
            current = await GetProject();
            var first = await db.ThesisProposalSubmissions.AsNoTracking().SingleAsync();
            var file = await db.ApprovalAttachments.AsNoTracking().SingleAsync();
            Assert.IsType<NotFoundResult>(await unrelatedTeacher.Download(current.Id, first.Id, file.Id, default));
            Assert.IsType<NotFoundResult>(await otherManager.Download(current.Id, first.Id, file.Id, default));
            Assert.IsType<EmptyResult>(await advisorController.Download(current.Id, first.Id, file.Id, default));
            var response = (MemoryStream)advisorController.Response.Body;
            Assert.Equal(firstFile, System.Text.Encoding.UTF8.GetString(response.ToArray()));
            Assert.IsType<NotFoundResult>(await unrelatedTeacher.Review(current.Id, first.Id,
                new ThesisProposalReview(true, null, current.Revision), default));
            Assert.IsType<BadRequestObjectResult>(await advisorController.Review(current.Id, first.Id,
                new ThesisProposalReview(false, null, current.Revision), default));
            Assert.IsType<NoContentResult>(await advisorController.Review(current.Id, first.Id,
                new ThesisProposalReview(false, "Expand the methodology", current.Revision), default));
            current = await GetProject();

            Assert.IsType<OkObjectResult>(await studentController.Submit(current.Id,
                Proposal(current.Revision, "%PDF-1.7 revised"), default));
            current = await GetProject();
            var second = await db.ThesisProposalSubmissions.AsNoTracking().SingleAsync(x => x.Version == 2);
            Assert.IsType<NotFoundResult>(await advisorController.Review(current.Id, first.Id,
                new ThesisProposalReview(true, null, current.Revision), default));
            Assert.IsType<NoContentResult>(await advisorController.Review(current.Id, second.Id,
                new ThesisProposalReview(true, "Ready", current.Revision), default));

            var versions = await db.ThesisProposalSubmissions.AsNoTracking().OrderBy(x => x.Version).ToListAsync();
            Assert.Equal(ThesisProposalStatus.Returned, versions[0].Status);
            Assert.Equal("Expand the methodology", versions[0].ReviewNote);
            Assert.Equal("Revised title", versions[1].Title);
            Assert.Equal(ThesisProposalStatus.Approved, versions[1].Status);
            Assert.Equal(ThesisProposalStatus.Approved, (await GetProject()).ProposalStatus);
            Assert.Equal(4, await db.Notifications.CountAsync());
            Assert.IsType<OkObjectResult>(await studentController.Project(current.Id, default));

            GraduationThesesController Controller(Guid userId, string role, DataScope dataScope = DataScope.Self, Guid? collegeId = null) =>
                new(db, new TestScope(new CurrentUserScope(userId, null, collegeId, dataScope, new HashSet<string> { role })),
                    configuration, new TestEnvironment { ContentRootPath = attachmentFolder.FullName },
                    NullLogger<GraduationThesesController>.Instance)
                { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } } } };

            Task<GraduationThesisProject> GetProject() => db.GraduationThesisProjects.AsNoTracking().SingleAsync();
        }
        finally
        {
            foreach (var file in attachmentFolder.EnumerateFiles()) file.Delete();
            attachmentFolder.Delete();
        }
    }

    private static ThesisProposalCreate Proposal(Guid revision, string content)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(content);
        return new ThesisProposalCreate
        {
            Revision = revision,
            Files = [new FormFile(new MemoryStream(bytes), 0, bytes.Length, "Files", "proposal.pdf")]
        };
    }

    private sealed class TestScope(CurrentUserScope current) : ICurrentUserDataScope
    {
        public CurrentUserScope Current => current;
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Jiaowu.Tests";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
