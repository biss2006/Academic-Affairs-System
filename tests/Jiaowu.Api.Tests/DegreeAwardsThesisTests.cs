using System.Text.Json;
using ClosedXML.Excel;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Tests;

public sealed class DegreeAwardsThesisTests
{
    [Fact]
    public async Task Degree_calculation_matches_graduation_year_and_keeps_published_thesis_snapshot()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var college = new College { Code = "D", Name = "College" };
        var major = new Major { Code = "D", Name = "Major", CollegeId = college.Id, DegreeType = "Engineering" };
        var cls = new AdministrativeClass { Code = "D", Name = "Class", MajorId = major.Id, Grade = 2026 };
        var student = new Student { StudentNumber = "D001", Name = "Student", AdministrativeClassId = cls.Id, EnrollmentYear = 2026, EnrollmentDate = new(2026, 9, 1) };
        var term = new AcademicTerm { Code = "D", Name = "Term", AcademicYear = "2029-2030", StartDate = new(2030, 2, 1), EndDate = new(2030, 7, 1) };
        var graduation = new GraduationAuditBatch { Name = "Graduation", GraduationYear = 2030, EnrollmentYear = 2026, Status = GraduationAuditBatchStatus.Published };
        var audit = new GraduationAuditResult { GraduationAuditBatchId = graduation.Id, StudentId = student.Id, MissingCourseNames = "", Conclusion = GraduationAuditConclusion.Eligible };
        var batch = new DegreeAwardBatch { Name = "Degree", DegreeName = "Engineering", GraduationYear = 2030, EnrollmentYear = 2026, MinimumGradePoint = 0, ThesisRequirement = DegreeThesisRequirement.PublishedPassed };
        db.AddRange(college, major, cls, student, term, graduation, audit, batch);
        await db.SaveChangesAsync();
        var controller = new DegreeAwardsController(db, new Scope(null)) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<OkObjectResult>(await controller.CalculateNow(batch.Id, default));
        Assert.Equal(DegreeThesisStatus.Missing, (await Result()).ThesisStatus);
        Assert.Equal(DegreeAwardConclusion.NotGranted, (await Result()).Conclusion);
        var thesisBatch = new GraduationThesisBatch { Name = "Theses", CollegeId = college.Id, AcademicTermId = term.Id, GraduationYear = 2029, ProposalDeadline = new(2030, 5, 1) };
        var thesis = new GraduationThesisProject { BatchId = thesisBatch.Id, StudentId = student.Id, GraduationYear = 2029, Title = "Research", Progress = ThesisProgress.Published, ResultPublishedAt = DateTime.UtcNow };
        db.AddRange(thesisBatch, thesis); await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await controller.CalculateNow(batch.Id, default));
        Assert.Equal(DegreeThesisStatus.Missing, (await Result()).ThesisStatus);
        thesis = await db.GraduationThesisProjects.SingleAsync();
        thesisBatch = await db.GraduationThesisBatches.SingleAsync();
        thesis.GraduationYear = 2030; thesisBatch.GraduationYear = 2030;
        thesis.Progress = ThesisProgress.ReadyToPublish; thesis.ResultPublishedAt = null;
        await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await controller.CalculateNow(batch.Id, default));
        Assert.Equal(DegreeThesisStatus.Unpublished, (await Result()).ThesisStatus);
        Assert.Null((await Result()).ThesisScore);
        var teacher = new Teacher { TeacherNumber = "D", Name = "Chair", CollegeId = college.Id };
        var panel = new ThesisDefensePanel { BatchId = thesisBatch.Id, Name = "Panel", Location = "Room", ChairId = teacher.Id, StartsAt = DateTime.UtcNow };
        var manuscript = new ThesisManuscript { ProjectId = thesis.Id, Version = 1 };
        var round = new ThesisDefenseRound { ProjectId = thesis.Id, PanelId = panel.Id, ManuscriptId = manuscript.Id, Round = 1, Score = 80, Decision = ThesisDefenseDecision.Failed };
        db.AddRange(teacher, panel, manuscript, round);
        thesis = await db.GraduationThesisProjects.SingleAsync();
        thesis.Progress = ThesisProgress.Published; thesis.ResultPublishedAt = DateTime.UtcNow; await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await controller.CalculateNow(batch.Id, default));
        Assert.Equal(DegreeThesisStatus.NotPassed, (await Result()).ThesisStatus);
        round = await db.ThesisDefenseRounds.SingleAsync();
        round.Decision = ThesisDefenseDecision.Revise; await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await controller.CalculateNow(batch.Id, default));
        var snapshot = await Result();
        Assert.Equal(DegreeAwardConclusion.Granted, snapshot.Conclusion);
        Assert.Equal(thesis.Id, snapshot.ThesisProjectId); Assert.Equal(80m, snapshot.ThesisScore);
        var foreignController = new DegreeAwardsController(db, new Scope(Guid.NewGuid()));
        var foreign = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await foreignController.GetBatch(batch.Id)).Value);
        Assert.Equal(0, foreign.GetProperty("Results").GetProperty("Total").GetInt32());
        Assert.IsType<NoContentResult>(await controller.Publish(batch.Id, default));
        round = await db.ThesisDefenseRounds.SingleAsync();
        round.Score = 20; round.Decision = ThesisDefenseDecision.Failed; await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await controller.CalculateNow(batch.Id, default));
        Assert.Equal(80m, (await Result()).ThesisScore); Assert.Equal(DegreeThesisStatus.Passed, (await Result()).ThesisStatus);
        var file = Assert.IsType<FileContentResult>(await controller.Export(batch.Id, null, null, null, null, null, null, default));
        using var workbook = new XLWorkbook(new MemoryStream(file.FileContents));
        Assert.Equal(80, workbook.Worksheet(1).Cell(2, 13).GetDouble());
        var archivedBatch = new DegreeAwardBatch { Name = "Archived required", DegreeName = "Engineering", GraduationYear = 2030, EnrollmentYear = 2026, MinimumGradePoint = 0, ThesisRequirement = DegreeThesisRequirement.ArchivedPassed };
        round = await db.ThesisDefenseRounds.SingleAsync();
        round.Score = 80; round.Decision = ThesisDefenseDecision.Passed;
        db.DegreeAwardBatches.Add(archivedBatch); await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await controller.CalculateNow(archivedBatch.Id, default));
        Assert.Equal(DegreeAwardConclusion.NotGranted, (await db.DegreeAwardResults.AsNoTracking().SingleAsync(x => x.DegreeAwardBatchId == archivedBatch.Id)).Conclusion);
        db.ThesisFinalSubmissions.Add(new ThesisFinalSubmission { ProjectId = thesis.Id, Version = 1, Status = ThesisArchiveStatus.Locked }); await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await controller.CalculateNow(archivedBatch.Id, default));
        Assert.Equal(DegreeAwardConclusion.Granted, (await db.DegreeAwardResults.AsNoTracking().SingleAsync(x => x.DegreeAwardBatchId == archivedBatch.Id)).Conclusion);
        Task<DegreeAwardResult> Result() => db.DegreeAwardResults.AsNoTracking().SingleAsync(x => x.DegreeAwardBatchId == batch.Id);
    }

    private sealed class Scope(Guid? collegeId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current => new(Guid.NewGuid(), null, collegeId, collegeId.HasValue ? DataScope.College : DataScope.All,
            new HashSet<string> { collegeId.HasValue ? SystemRoles.CollegeAdmin : SystemRoles.AcademicAdmin });
    }
}
