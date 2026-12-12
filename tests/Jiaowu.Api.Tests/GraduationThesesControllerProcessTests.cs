using ClosedXML.Excel;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jiaowu.Api.Tests;

public sealed partial class GraduationThesesControllerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Process_TaskAndMidtermGateSubmissions_ExtensionsRequireCollege_ChangesInvalidatePriorApprovals(bool processRequired)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var college = new College { Code = "PROC", Name = "College" };
        var major = new Major { Code = "PROC", Name = "Major", CollegeId = college.Id, DegreeType = "Engineering" };
        var cls = new AdministrativeClass { Code = "PROC", Name = "Class", MajorId = major.Id, Grade = 2026 };
        var term = new AcademicTerm { Code = "PROC", Name = "Term", AcademicYear = "2029-2030", StartDate = new(2030, 2, 1), EndDate = new(2030, 7, 1) };
        var teacherUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "advisor", DisplayName = "Advisor", IsEnabled = true };
        var studentUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "student", DisplayName = "Student", IsEnabled = true };
        var role = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.Teacher };
        var teacher = new Teacher { TeacherNumber = "PROC", Name = "Advisor", CollegeId = college.Id, UserId = teacherUser.Id };
        var student = new Student { StudentNumber = "PROC", Name = "Student", AdministrativeClassId = cls.Id, UserId = studentUser.Id, EnrollmentYear = 2026, EnrollmentDate = new(2026, 9, 1) };
        var batch = new GraduationThesisBatch { Name = "Process", CollegeId = college.Id, AcademicTermId = term.Id, GraduationYear = 2030,
            ProposalDeadline = new(2099, 5, 1), ManuscriptDeadline = new(2099, 7, 1), IsOpen = true, ProcessManagementEnabled = processRequired };
        var project = new GraduationThesisProject { BatchId = batch.Id, StudentId = student.Id, GraduationYear = 2030, Title = "Original", AdvisorId = teacher.Id };
        db.AddRange(college, major, cls, term, teacherUser, studentUser, role, teacher, student, batch, project,
            new IdentityUserRole<Guid> { UserId = teacherUser.Id, RoleId = role.Id });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var folder = Directory.CreateTempSubdirectory("jiaowu-thesis-process-");
        try
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Attachments:LocalPath"] = folder.FullName }).Build();
            var learner = Controller(studentUser.Id, SystemRoles.Student);
            var advisor = Controller(teacherUser.Id, SystemRoles.Teacher);
            var manager = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, college.Id);
            var outsider = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, Guid.NewGuid());
            Assert.IsType<NotFoundResult>(await outsider.ProcessDetails(project.Id, default));
            Assert.Equal(!processRequired, Payload(await learner.Project(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            if (processRequired) Assert.IsType<BadRequestObjectResult>(await learner.Submit(project.Id, Proposal(await Revision(), "%PDF-1.7 before task"), default));
            Assert.IsType<ForbidResult>(await learner.CreateProcessRecord(project.Id, new(await Revision(), ThesisProcessKind.TaskBook, "Self-issued task"), default));
            Assert.IsType<NoContentResult>(await advisor.CreateProcessRecord(project.Id, new(await Revision(), ThesisProcessKind.TaskBook, "Tasks and schedule"), default));
            var task = await Latest(ThesisProcessKind.TaskBook);
            Assert.IsType<ForbidResult>(await learner.WithdrawProcess(project.Id, task.Id, new(task.Revision), default));
            Assert.IsType<NoContentResult>(await advisor.WithdrawProcess(project.Id, task.Id, new(task.Revision), default));
            Assert.IsType<ConflictObjectResult>(await learner.ReviewProcess(project.Id, task.Id, "acknowledge", new(true, null, task.Revision), default));
            Assert.IsType<NoContentResult>(await advisor.CreateProcessRecord(project.Id, new(await Revision(), ThesisProcessKind.TaskBook, "Corrected tasks and schedule"), default));
            task = await Latest(ThesisProcessKind.TaskBook);
            Assert.True(await db.Notifications.AnyAsync(x => x.UserId == studentUser.Id && x.LinkUrl == $"/graduation-theses?tab=student&process={project.Id}"));
            Assert.IsType<NoContentResult>(await learner.ReviewProcess(project.Id, task.Id, "acknowledge", new(true, null, task.Revision), default));
            Assert.True(await db.Notifications.AnyAsync(x => x.UserId == teacherUser.Id && x.LinkUrl == $"/graduation-theses?tab=advisor&process={project.Id}"));
            Assert.True(Payload(await learner.Project(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            Assert.IsType<OkObjectResult>(await learner.Submit(project.Id, Proposal(await Revision(), "%PDF-1.7 valid proposal"), default));
            var proposal = await db.ThesisProposalSubmissions.AsNoTracking().SingleAsync();
            Assert.IsType<NoContentResult>(await advisor.Review(project.Id, proposal.Id, new(true, null, await Revision()), default));
            Assert.Equal(!processRequired, Payload(await learner.Workflow(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            if (processRequired) Assert.IsType<BadRequestObjectResult>(await learner.SubmitManuscript(project.Id, Proposal(await Revision(), "%PDF-1.7 before midterm"), default));
            Assert.IsType<NoContentResult>(await learner.CreateProcessRecord(project.Id, new(await Revision(), ThesisProcessKind.Guidance, "Progress discussion"), default));
            Assert.IsType<NoContentResult>(await learner.CreateProcessRecord(project.Id, new(await Revision(), ThesisProcessKind.Midterm, "Progress and next steps"), default));
            var midterm = await Latest(ThesisProcessKind.Midterm);
            Assert.IsType<NoContentResult>(await learner.WithdrawProcess(project.Id, midterm.Id, new(midterm.Revision), default));
            Assert.IsType<NoContentResult>(await learner.CreateProcessRecord(project.Id, new(await Revision(), ThesisProcessKind.Midterm, "Corrected progress and next steps"), default));
            midterm = await Latest(ThesisProcessKind.Midterm);
            Assert.IsType<ForbidResult>(await learner.ReviewProcess(project.Id, midterm.Id, "advisor-review", new(true, null, midterm.Revision), default));
            Assert.IsType<NoContentResult>(await advisor.ReviewProcess(project.Id, midterm.Id, "advisor-review", new(true, "Good progress", midterm.Revision), default));
            Assert.True(Payload(await learner.Workflow(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            midterm = await Latest(ThesisProcessKind.Midterm);
            Assert.IsType<ConflictObjectResult>(await learner.WithdrawProcess(project.Id, midterm.Id, new(midterm.Revision), default));
            Assert.IsType<NoContentResult>(await learner.CreateProcessRecord(project.Id,
                new(await Revision(), ThesisProcessKind.Extension, "Need additional time", ExtendProposal: false, RequestedDeadline: new(2099, 8, 1)), default));
            var extension = await Latest(ThesisProcessKind.Extension);
            Assert.IsType<ConflictObjectResult>(await manager.ReviewProcess(project.Id, extension.Id, "college-review", new(true, null, extension.Revision), default));
            Assert.IsType<NoContentResult>(await advisor.ReviewProcess(project.Id, extension.Id, "advisor-review", new(true, null, extension.Revision), default));
            extension = await Latest(ThesisProcessKind.Extension);
            Assert.IsType<NoContentResult>(await learner.WithdrawProcess(project.Id, extension.Id, new(extension.Revision), default));
            var notificationsAfterWithdraw = await db.Notifications.CountAsync();
            Assert.IsType<ConflictObjectResult>(await manager.ReviewProcess(project.Id, extension.Id, "college-review", new(true, null, extension.Revision), default));
            Assert.Equal(notificationsAfterWithdraw, await db.Notifications.CountAsync());
            Assert.IsType<NoContentResult>(await learner.CreateProcessRecord(project.Id,
                new(await Revision(), ThesisProcessKind.Extension, "Revised request", ExtendProposal: false, RequestedDeadline: new(2099, 8, 1)), default));
            extension = await Latest(ThesisProcessKind.Extension);
            Assert.IsType<NoContentResult>(await advisor.ReviewProcess(project.Id, extension.Id, "advisor-review", new(true, null, extension.Revision), default));
            extension = await Latest(ThesisProcessKind.Extension);
            Assert.Null((await db.GraduationThesisProjects.AsNoTracking().SingleAsync()).ManuscriptDeadlineOverride);
            Assert.IsType<NoContentResult>(await manager.ReviewProcess(project.Id, extension.Id, "college-review", new(true, null, extension.Revision), default));
            Assert.Equal("2099-08-01", Payload(await learner.Workflow(project.Id, default)).GetProperty("manuscriptDeadline").GetString());
            Assert.IsType<NoContentResult>(await learner.CreateProcessRecord(project.Id,
                new(await Revision(), ThesisProcessKind.AssignmentChange, "Research direction changed", "New topic", teacher.Id), default));
            var change = await Latest(ThesisProcessKind.AssignmentChange);
            Assert.IsType<NoContentResult>(await advisor.ReviewProcess(project.Id, change.Id, "advisor-review", new(true, null, change.Revision), default));
            change = await Latest(ThesisProcessKind.AssignmentChange);
            Assert.IsType<NoContentResult>(await manager.ReviewProcess(project.Id, change.Id, "college-review", new(true, null, change.Revision), default));
            var changed = await db.GraduationThesisProjects.AsNoTracking().SingleAsync();
            Assert.Equal("New topic", changed.Title); Assert.Equal(ThesisProposalStatus.NotSubmitted, changed.ProposalStatus);
            Assert.Equal(!processRequired, Payload(await learner.Project(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            Assert.True((await Latest(ThesisProcessKind.TaskBook)).IsSuperseded);
            Assert.IsType<NoContentResult>(await manager.Assign(project.Id, new("Original", teacher.Id, await Revision(), "Return to original topic"), default));
            Assert.Equal(!processRequired, Payload(await learner.Project(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            Assert.IsType<ConflictObjectResult>(await learner.ReviewProcess(project.Id, task.Id, "acknowledge", new(true, null, task.Revision), default));


            var export = Assert.IsType<FileContentResult>(await manager.ExportArchive(batch.Id, default));
            using var workbook = new XLWorkbook(new MemoryStream(export.FileContents));
            Assert.Contains(workbook.Worksheet("过程记录").RowsUsed().Skip(1), row => row.Cell(4).GetString() == "已撤回");

            Task<Guid> Revision() => db.GraduationThesisProjects.Select(x => x.Revision).SingleAsync();
            Task<ThesisProcessRecord> Latest(ThesisProcessKind kind) => db.ThesisProcessRecords.AsNoTracking().Where(x => x.Kind == kind).OrderByDescending(x => x.CreatedAt).FirstAsync();
            GraduationThesesController Controller(Guid uid, string roleName, Guid? cid = null) => new(db,
                new TestScope(new CurrentUserScope(uid, null, cid, cid.HasValue ? DataScope.College : DataScope.Self, new HashSet<string> { roleName })),
                config, new TestEnvironment { ContentRootPath = folder.FullName }, NullLogger<GraduationThesesController>.Instance)
                { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } } } };
        }
        finally { foreach (var file in folder.EnumerateFiles()) file.Delete(); folder.Delete(); }
    }
}
