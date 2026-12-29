using Jiaowu.Api.Modules.Theses.Contracts;
using System.Text.Json;
using ClosedXML.Excel;
using System.Text.Json.Serialization;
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReviewAndDefensePinVersions_ChairRecordsRounds_StudentSeesFinalScoreOnlyAfterPublication(bool quality)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var college = new College { Code = "CS", Name = "Computer science" };
        var major = new Major { Code = "CS", Name = "Computer science", CollegeId = college.Id, DegreeType = "Engineering" };
        var studentClass = new AdministrativeClass { Code = "CS1", Name = "Class 1", MajorId = major.Id, Grade = 2028 };
        var term = new AcademicTerm
        {
            Code = "2032-2", Name = "Spring", AcademicYear = "2031–2032",
            StartDate = new DateOnly(2032, 2, 1), EndDate = new DateOnly(2032, 7, 1)
        };
        var studentUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "student", DisplayName = "Student", IsEnabled = true };
        var teacherRole = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.Teacher };
        var student = new Student
        {
            StudentNumber = "S1", Name = "Student", EnrollmentYear = 2028, AdministrativeClassId = studentClass.Id,
            UserId = studentUser.Id, EnrollmentDate = new DateOnly(2028, 9, 1)
        };
        db.AddRange(college, major, studentClass, term, studentUser, teacherRole, student);
        var advisor = AddTeacher("A");
        var reviewer = AddTeacher("R");
        var chair = AddTeacher("C");
        var batch = new GraduationThesisBatch
        {
            Name = "Thesis 2032", GraduationYear = 2032, CollegeId = college.Id, AcademicTermId = term.Id,
            IsOpen = true, ProposalDeadline = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)),
            QualityManagementEnabled = quality, AdvisorWeight = 30, ReviewerWeight = 30, DefenseWeight = 40,
        };
        var project = new GraduationThesisProject
        {
            BatchId = batch.Id, GraduationYear = batch.GraduationYear, StudentId = student.Id,
            Title = "Campus map", AdvisorId = advisor.Id, ProposalStatus = ThesisProposalStatus.Approved
        };
        db.AddRange(batch, project);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var folder = Directory.CreateTempSubdirectory("jiaowu-thesis-workflow-");
        try
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Attachments:LocalPath"] = folder.FullName }).Build();
            var studentController = Controller(studentUser.Id, SystemRoles.Student);
            var advisorController = Controller(advisor.UserId!.Value, SystemRoles.Teacher);
            var reviewerController = Controller(reviewer.UserId!.Value, SystemRoles.Teacher);
            var chairController = Controller(chair.UserId!.Value, SystemRoles.Teacher);
            var collegeController = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, DataScope.College, college.Id);
            var outsideController = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, DataScope.College, Guid.NewGuid());

            var expectedScore = quality ? 81.10m : 90.25m;
            if (quality)
            {
                Assert.IsType<BadRequestObjectResult>(await collegeController.CreateBatch(new ThesisBatchCreate("Invalid weights", 2032,
                    college.Id, term.Id, new DateOnly(2099, 5, 1), QualityManagementEnabled: true, AdvisorWeight: 40, ReviewerWeight: 40, DefenseWeight: 40), default));
                await db.GraduationThesisProjects.Where(x => x.Id == project.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProposalStatus, ThesisProposalStatus.NotSubmitted));
                db.ChangeTracker.Clear();
                Assert.IsType<OkObjectResult>(await studentController.Submit(project.Id, Proposal(await Revision(), "%PDF-1.7 proposal"), default));
                var approvedProposal = await db.ThesisProposalSubmissions.AsNoTracking().SingleAsync();
                Assert.IsType<NoContentResult>(await advisorController.Review(project.Id, approvedProposal.Id, new ThesisProposalReview(true, null, await Revision()), default));
            }
            Assert.IsType<NotFoundResult>(await reviewerController.Workflow(project.Id, default));
            Assert.IsType<NotFoundResult>(await outsideController.Workflow(project.Id, default));
            var beforeSubmit = Payload(await studentController.Workflow(project.Id, default));
            Assert.True(beforeSubmit.GetProperty("canSubmit").GetBoolean());

            Assert.IsType<BadRequestObjectResult>(await studentController.SubmitManuscript(project.Id, Proposal(await Revision(), "not a PDF"), default));
            Assert.IsType<OkObjectResult>(await studentController.SubmitManuscript(project.Id, Proposal(await Revision(), "%PDF-1.7 manuscript"), default));
            var paper = await db.ThesisManuscripts.AsNoTracking().SingleAsync();
            var file = await db.ApprovalAttachments.AsNoTracking().SingleAsync(x => x.ApprovalId == paper.Id);
            Assert.IsType<NotFoundResult>(await reviewerController.DownloadManuscript(project.Id, paper.Id, file.Id, default));
            if (quality)
                Assert.IsType<BadRequestObjectResult>(await advisorController.AdviseManuscript(project.Id, paper.Id,
                    new ThesisProposalReview(true, "Missing score", await Revision()), default));
            Assert.IsType<NoContentResult>(await advisorController.AdviseManuscript(project.Id, paper.Id,
                new ThesisProposalReview(true, "Ready for review", await Revision(), quality ? 80m : null), default));
            Assert.IsType<BadRequestObjectResult>(await collegeController.AssignReviewer(project.Id, paper.Id,
                new ThesisReviewerAssignment(advisor.Id, await Revision()), default));
            Assert.IsType<NoContentResult>(await collegeController.AssignReviewer(project.Id, paper.Id,
                new ThesisReviewerAssignment(reviewer.Id, await Revision()), default));

            Assert.True(Payload(await reviewerController.Workflow(project.Id, default)).GetProperty("canReview").GetBoolean());
            Assert.Equal(1, Payload(await reviewerController.ReviewTasks(null, progress: ThesisProgress.ReviewerReview))
                .GetProperty("total").GetInt32());
            Assert.IsType<EmptyResult>(await reviewerController.DownloadManuscript(project.Id, paper.Id, file.Id, default));
            Assert.IsType<NoContentResult>(await reviewerController.ReviewManuscript(project.Id, paper.Id,
                new ThesisProposalReview(true, "Suitable for defense", await Revision(), quality ? 70m : null), default));
            Assert.IsType<OkObjectResult>(await collegeController.CreateDefensePanel(batch.Id,
                new ThesisDefensePanelRequest("Panel A", DateTimeOffset.UtcNow, "Room 403", chair.Id, [reviewer.Id]), default));
            var panel = await db.ThesisDefensePanels.AsNoTracking().SingleAsync();
            Assert.IsType<OkObjectResult>(await collegeController.DefensePanels(batch.Id, default));
            if (quality)
            {
                Assert.IsType<BadRequestObjectResult>(await collegeController.ScheduleDefense(project.Id, new ThesisDefenseSchedule(panel.Id, await Revision()), default));
                Assert.IsType<NotFoundResult>(await outsideController.ReviewDefenseEligibility(project.Id, new ThesisProposalReview(true, "Checked", await Revision()), default));
                Assert.IsType<NoContentResult>(await collegeController.ReviewDefenseEligibility(project.Id, new ThesisProposalReview(true, "Checked", await Revision()), default));
            }
            Assert.IsType<NoContentResult>(await collegeController.ScheduleDefense(project.Id,
                new ThesisDefenseSchedule(panel.Id, await Revision()), default));
            var firstRound = await db.ThesisDefenseRounds.AsNoTracking().SingleAsync();
            Assert.Equal(paper.Id, firstRound.ManuscriptId);
            Assert.False(Payload(await reviewerController.Workflow(project.Id, default)).GetProperty("canRecordDefense").GetBoolean());
            Assert.True(Payload(await chairController.Workflow(project.Id, default)).GetProperty("canRecordDefense").GetBoolean());
            Assert.Equal(1, Payload(await chairController.DefenseTasks(null, progress: ThesisProgress.DefenseScheduled))
                .GetProperty("total").GetInt32());
            Assert.IsType<NotFoundResult>(await reviewerController.RecordDefense(project.Id, firstRound.Id,
                new ThesisDefenseResult(ThesisDefenseDecision.Passed, 90m, null, await Revision()), default));
            if (quality)
            {
                await db.ThesisDefenseRounds.Where(x => x.Id == firstRound.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.DefenseWeight, 99));
                db.ChangeTracker.Clear();
                Assert.IsType<BadRequestObjectResult>(await chairController.RecordDefense(project.Id, firstRound.Id,
                    new ThesisDefenseResult(ThesisDefenseDecision.Passed, 90m, null, await Revision()), default));
                await db.SaveChangesAsync();
                var untouched = await db.ThesisDefenseRounds.AsNoTracking().SingleAsync();
                Assert.Null(untouched.Decision);
                Assert.Null(untouched.DefenseScore);
                Assert.Null(untouched.Score);
                await db.ThesisDefenseRounds.Where(x => x.Id == firstRound.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.DefenseWeight, firstRound.DefenseWeight));
            }
            Assert.IsType<NoContentResult>(await chairController.RecordDefense(project.Id, firstRound.Id,
                new ThesisDefenseResult(ThesisDefenseDecision.Redefend, 58m, "Explain the model", await Revision()), default));

            var hidden = Payload(await studentController.Workflow(project.Id, default));
            Assert.Equal("Redefend", hidden.GetProperty("rounds")[0].GetProperty("decision").GetString());
            Assert.Equal(JsonValueKind.Null, hidden.GetProperty("rounds")[0].GetProperty("score").ValueKind);
            Assert.Equal(JsonValueKind.Null, hidden.GetProperty("result").ValueKind);
            Assert.IsType<NoContentResult>(await collegeController.ScheduleDefense(project.Id,
                new ThesisDefenseSchedule(panel.Id, await Revision()), default));
            var secondRound = await db.ThesisDefenseRounds.AsNoTracking().SingleAsync(x => x.Round == 2);
            Assert.Equal(paper.Id, secondRound.ManuscriptId);
            Assert.IsType<NoContentResult>(await chairController.RecordDefense(project.Id, secondRound.Id,
                new ThesisDefenseResult(ThesisDefenseDecision.Revise, 90.25m, "Add sources", await Revision()), default));
            Assert.IsType<ConflictObjectResult>(await collegeController.PublishResults(batch.Id, await PublishRequest(), default));

            Assert.IsType<OkObjectResult>(await studentController.SubmitManuscript(project.Id, Proposal(await Revision(), "%PDF-1.7 revised"), default));
            var revised = await db.ThesisManuscripts.AsNoTracking().SingleAsync(x => x.Version == 2);
            Assert.True(revised.IsDefenseRevision);
            var revisionFile = await db.ApprovalAttachments.AsNoTracking().SingleAsync(x => x.ApprovalId == revised.Id);
            Assert.IsType<NotFoundResult>(await reviewerController.DownloadManuscript(project.Id, revised.Id, revisionFile.Id, default));
            Assert.IsType<NoContentResult>(await advisorController.AdviseManuscript(project.Id, revised.Id,
                new ThesisProposalReview(true, null, await Revision()), default));
            if (quality)
            {
                var snapshot = await db.ThesisDefenseRounds.AsNoTracking().SingleAsync(x => x.Round == 2);
                Assert.Equal(80m, snapshot.AdvisorScore); Assert.Equal(70m, snapshot.ReviewerScore);
                Assert.Equal(90.25m, snapshot.DefenseScore); Assert.Equal(81.10m, snapshot.Score);
            }

            var resultList = Payload(await collegeController.BatchResults(batch.Id, ct: default));
            Assert.Equal("Passed", resultList.GetProperty("items")[0].GetProperty("result").GetProperty("decision").GetString());
            Assert.Equal(JsonValueKind.Null, Payload(await studentController.Workflow(project.Id, default)).GetProperty("result").ValueKind);
            Assert.IsType<NotFoundResult>(await outsideController.PublishResults(batch.Id, await PublishRequest(), default));
            Assert.IsType<NoContentResult>(await collegeController.PublishResults(batch.Id, await PublishRequest(), default));
            var published = Payload(await studentController.Workflow(project.Id, default));
            Assert.True(published.GetProperty("canViewArchive").GetBoolean());
            Assert.False(Payload(await reviewerController.Workflow(project.Id, default)).GetProperty("canViewArchive").GetBoolean());
            Assert.False(Payload(await chairController.Workflow(project.Id, default)).GetProperty("canViewArchive").GetBoolean());
            Assert.Equal(expectedScore, published.GetProperty("result").GetProperty("score").GetDecimal());
            Assert.Equal("Passed", published.GetProperty("result").GetProperty("decision").GetString());
            Assert.Equal(ThesisDefenseDecision.Revise, (await db.ThesisDefenseRounds.AsNoTracking().SingleAsync(x => x.Id == secondRound.Id)).Decision);
            Assert.IsType<ConflictObjectResult>(await collegeController.PublishResults(batch.Id, await PublishRequest(), default));
            Assert.Single(await db.Notifications.Where(x => x.UserId == studentUser.Id && x.Title == "毕业论文答辩结果已发布").ToListAsync());

            Assert.True(Payload(await studentController.ArchiveDetails(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            await db.Students.Where(x => x.Id == student.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsArchived, true));
            db.ChangeTracker.Clear();
            Assert.False(Payload(await studentController.ArchiveDetails(project.Id, default)).GetProperty("canSubmit").GetBoolean());
            Assert.IsType<BadRequestObjectResult>(await studentController.SubmitFinal(project.Id,
                Proposal(await Revision(), "%PDF-1.7 archived student"), default));
            await db.Students.Where(x => x.Id == student.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsArchived, false));
            db.ChangeTracker.Clear();
            Assert.IsType<NotFoundResult>(await outsideController.ExportArchive(batch.Id, default));
            Assert.IsType<OkObjectResult>(await studentController.SubmitFinal(project.Id,
                Proposal(await Revision(), "%PDF-1.7 final v1"), default));
            var final1 = await db.ThesisFinalSubmissions.AsNoTracking().SingleAsync();
            if (quality)
            {
                Assert.IsType<ConflictObjectResult>(await collegeController.ReviewFinal(project.Id, final1.Id, new ThesisProposalReview(true, null, await Revision()), default));
                Assert.IsType<NoContentResult>(await advisorController.AdviseFinal(project.Id, final1.Id, new ThesisProposalReview(true, "Final checked", await Revision()), default));
            }
            Assert.Equal(1, Payload(await collegeController.BatchProjects(batch.Id, null, null, archiveStatus: ThesisArchiveStatus.Pending))
                .GetProperty("total").GetInt32());
            Assert.IsType<BadRequestObjectResult>(await collegeController.ReviewFinal(project.Id, final1.Id,
                new ThesisProposalReview(false, "", await Revision()), default));
            Assert.IsType<NotFoundResult>(await outsideController.ReviewFinal(project.Id, final1.Id,
                new ThesisProposalReview(true, null, await Revision()), default));
            Assert.IsType<NoContentResult>(await collegeController.ReviewFinal(project.Id, final1.Id,
                new ThesisProposalReview(false, "Add the title page", await Revision()), default));
            Assert.IsType<OkObjectResult>(await studentController.SubmitFinal(project.Id,
                Proposal(await Revision(), "%PDF-1.7 final v2"), default));
            var final2 = await db.ThesisFinalSubmissions.AsNoTracking().SingleAsync(x => x.Version == 2);
            if (quality)
            {
                Assert.IsType<ConflictObjectResult>(await collegeController.ReviewFinal(project.Id, final2.Id, new ThesisProposalReview(true, null, await Revision()), default));
                Assert.IsType<NoContentResult>(await advisorController.AdviseFinal(project.Id, final2.Id, new ThesisProposalReview(true, "Final checked", await Revision()), default));
            }
            Assert.IsType<ConflictObjectResult>(await collegeController.ReviewFinal(project.Id, final1.Id,
                new ThesisProposalReview(true, null, await Revision()), default));
            if (quality)
            {
                await db.ThesisProposalSubmissions.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, ThesisProposalStatus.Returned));
                db.ChangeTracker.Clear();
                Assert.IsType<BadRequestObjectResult>(await collegeController.ReviewFinal(project.Id, final2.Id,
                    new ThesisProposalReview(true, null, await Revision()), default));
                await db.ThesisProposalSubmissions.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, ThesisProposalStatus.Approved));
                db.ChangeTracker.Clear();
            }
            Assert.IsType<NoContentResult>(await collegeController.ReviewFinal(project.Id, final2.Id,
                new ThesisProposalReview(true, null, await Revision()), default));
            Assert.IsType<BadRequestObjectResult>(await studentController.SubmitFinal(project.Id,
                Proposal(await Revision(), "%PDF-1.7 replacement"), default));
            Assert.IsType<ConflictObjectResult>(await collegeController.ReviewFinal(project.Id, final2.Id,
                new ThesisProposalReview(false, "Late change", await Revision()), default));
            var finalFile = await db.ApprovalAttachments.AsNoTracking().SingleAsync(x => x.ApprovalId == final2.Id);
            Assert.IsType<NotFoundResult>(await reviewerController.DownloadFinal(project.Id, final2.Id, finalFile.Id, default));
            Assert.IsType<EmptyResult>(await collegeController.DownloadFinal(project.Id, final2.Id, finalFile.Id, default));
            var originalCulture = System.Globalization.CultureInfo.CurrentUICulture;
            try
            {
                System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
                var english = Assert.IsType<FileContentResult>(await collegeController.ExportArchive(batch.Id, default));
                Assert.Equal($"Thesis archive-{batch.GraduationYear}.xlsx", english.FileDownloadName);
                using var book = new XLWorkbook(new MemoryStream(english.FileContents));
                Assert.Equal("Locked", book.Worksheet("Results ledger").Cell(2, 12).GetString());
                Assert.Equal((double)expectedScore, book.Worksheet("Results ledger").Cell(2, 9).GetDouble());
                Assert.Equal("Returned", book.Worksheet("Materials manifest").Cell(quality ? 5 : 4, 9).GetString());
            }
            finally { System.Globalization.CultureInfo.CurrentUICulture = originalCulture; }
            var exported = Assert.IsType<FileContentResult>(await collegeController.ExportArchive(batch.Id, default));
            using var workbook = new XLWorkbook(new MemoryStream(exported.FileContents));
            Assert.Equal("S1", workbook.Worksheet("结果台账").Cell(2, 5).GetString());
            Assert.Equal((double)expectedScore, workbook.Worksheet("结果台账").Cell(2, 9).GetDouble());
            if (quality)
            {
                Assert.Equal(80, workbook.Worksheet("结果台账").Cell(2, 15).GetDouble());
                Assert.Equal(30, workbook.Worksheet("结果台账").Cell(2, 18).GetDouble());
            }
            Assert.Equal("已锁定", workbook.Worksheet("结果台账").Cell(2, 12).GetString());
            Assert.Equal("已退回", workbook.Worksheet("材料清单").Cell(quality ? 5 : 4, 9).GetString());
            Assert.Equal("已锁定", workbook.Worksheet("材料清单").Cell(quality ? 6 : 5, 9).GetString());

            Task<Guid> Revision() => db.GraduationThesisProjects.Where(x => x.Id == project.Id).Select(x => x.Revision).SingleAsync();
            async Task<ThesisPublishRequest> PublishRequest() => new([new ThesisResultRevision(project.Id, await Revision())]);
            GraduationThesesController Controller(Guid uid, string role, DataScope scope = DataScope.Self, Guid? collegeId = null) =>
                new(db, new TestScope(new CurrentUserScope(uid, null, collegeId, scope, new HashSet<string> { role })),
                    config, new TestEnvironment { ContentRootPath = folder.FullName }, NullLogger<GraduationThesesController>.Instance)
                { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } } } };
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles()) file.Delete();
            folder.Delete();
        }

        Teacher AddTeacher(string code)
        {
            var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = code, DisplayName = code, IsEnabled = true };
            var teacher = new Teacher { TeacherNumber = code, Name = code, CollegeId = college.Id, UserId = user.Id };
            db.AddRange(user, teacher, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = teacherRole.Id });
            return teacher;
        }
    }

    private static JsonElement Payload(IActionResult action)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(action).Value, options);
    }
}
