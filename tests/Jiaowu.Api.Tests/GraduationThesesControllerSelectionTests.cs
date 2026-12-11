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
    [Fact]
    public async Task Selection_ReservesCapacity_RequiresCollegeConfirmation_AndSupportsCustomTopics()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var college = new College { Code = "SEL", Name = "Selection college" };
        var major = new Major { Code = "SEL", Name = "Major", CollegeId = college.Id, DegreeType = "Engineering" };
        var cls = new AdministrativeClass { Code = "SEL", Name = "Class", MajorId = major.Id, Grade = 2026 };
        var term = new AcademicTerm { Code = "SEL", Name = "Term", AcademicYear = "2029-2030", StartDate = new(2030, 2, 1), EndDate = new(2030, 7, 1) };
        var teacherUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "advisor", DisplayName = "Advisor", IsEnabled = true };
        var role = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.Teacher };
        var teacher = new Teacher { TeacherNumber = "SEL", Name = "Advisor", CollegeId = college.Id, UserId = teacherUser.Id };
        var batch = new GraduationThesisBatch { Name = "Selection", CollegeId = college.Id, AcademicTermId = term.Id,
            GraduationYear = 2030, ProposalDeadline = new(2099, 7, 1), SelectionEnabled = true, SelectionDeadline = new(2099, 6, 1) };
        db.AddRange(college, major, cls, term, teacherUser, role, teacher, batch,
            new IdentityUserRole<Guid> { UserId = teacherUser.Id, RoleId = role.Id });
        var first = AddStudent("SEL1");
        var second = AddStudent("SEL2");
        var collegeRole = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.CollegeAdmin };
        var specialistRole = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.DormitoryAdmin };
        var ownManager = new ApplicationUser { Id = Guid.NewGuid(), UserName = "own-manager", DisplayName = "College manager", CollegeId = college.Id };
        var otherManager = new ApplicationUser { Id = Guid.NewGuid(), UserName = "other-manager", DisplayName = "Other college manager", CollegeId = Guid.NewGuid() };
        var disabledManager = new ApplicationUser { Id = Guid.NewGuid(), UserName = "disabled-manager", DisplayName = "Disabled", CollegeId = college.Id, IsEnabled = false };
        db.AddRange(collegeRole, specialistRole, ownManager, otherManager, disabledManager,
            new IdentityUserRole<Guid> { UserId = ownManager.Id, RoleId = collegeRole.Id },
            new IdentityUserRole<Guid> { UserId = otherManager.Id, RoleId = collegeRole.Id },
            new IdentityUserRole<Guid> { UserId = otherManager.Id, RoleId = specialistRole.Id },
            new IdentityUserRole<Guid> { UserId = disabledManager.Id, RoleId = collegeRole.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var manager = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, college.Id);
        var outsider = Controller(Guid.NewGuid(), SystemRoles.CollegeAdmin, Guid.NewGuid());
        var advisor = Controller(teacherUser.Id, SystemRoles.Teacher);
        var student1 = Controller(first.UserId, SystemRoles.Student);
        var student2 = Controller(second.UserId, SystemRoles.Student);

        Assert.IsType<NotFoundResult>(await outsider.SelectionDetails(batch.Id, default));
        Assert.IsType<OkObjectResult>(await student1.SelectionDetails(batch.Id, default));
        Assert.IsType<NoContentResult>(await advisor.ProposeTopic(batch.Id, new("Topic", "Research and deliverables", 1), default));
        var topicReminder = Assert.Single(await db.Notifications.AsNoTracking().Where(x => x.UserId == ownManager.Id).ToListAsync());
        Assert.Equal($"/graduation-theses?tab=manage&selection={batch.Id}", topicReminder.LinkUrl);
        Assert.False(await db.Notifications.AnyAsync(x => x.UserId == otherManager.Id || x.UserId == disabledManager.Id));
        Assert.Contains(await db.Set<NotificationTranslation>().AsNoTracking().Where(x => x.NotificationId == topicReminder.Id).ToListAsync(), x => x.Culture == "en-US" && x.Title == "Thesis topic awaiting college review");
        var topic = await db.ThesisTopics.AsNoTracking().SingleAsync();
        Assert.IsType<BadRequestObjectResult>(await student1.ApplyTopic(first.ProjectId,
            new(await Revision(first.ProjectId), topic.Id, Guid.Empty, null, "Interested"), default));
        Assert.IsType<NotFoundResult>(await outsider.ReviewTopic(topic.Id, new(true, null, topic.Revision), default));
        Assert.IsType<NoContentResult>(await manager.ReviewTopic(topic.Id, new(true, null, topic.Revision), default));
        Assert.IsType<NoContentResult>(await student1.ApplyTopic(first.ProjectId,
            new(await Revision(first.ProjectId), topic.Id, Guid.Empty, null, "Interested"), default));
        var firstApp = await Application(first.ProjectId);
        Assert.IsType<BadRequestObjectResult>(await student1.ApplyTopic(first.ProjectId,
            new(await Revision(first.ProjectId), topic.Id, Guid.Empty, null, "Duplicate"), default));
        Assert.IsType<NoContentResult>(await advisor.AcceptSelection(firstApp.Id, new(true, null, firstApp.Revision), default));
        Assert.Null((await db.GraduationThesisProjects.AsNoTracking().SingleAsync(x => x.Id == first.ProjectId)).Title);
        Assert.IsType<NoContentResult>(await student2.ApplyTopic(second.ProjectId,
            new(await Revision(second.ProjectId), topic.Id, Guid.Empty, null, "Second applicant"), default));
        var secondApp = await Application(second.ProjectId);
        Assert.IsType<BadRequestObjectResult>(await advisor.AcceptSelection(secondApp.Id, new(true, null, secondApp.Revision), default));
        firstApp = await Application(first.ProjectId);
        Assert.IsType<NoContentResult>(await student1.WithdrawSelection(firstApp.Id, new(firstApp.Revision), default));
        Assert.IsType<NoContentResult>(await advisor.AcceptSelection(secondApp.Id, new(true, null, secondApp.Revision), default));
        secondApp = await Application(second.ProjectId);
        Assert.IsType<NoContentResult>(await manager.ConfirmSelection(secondApp.Id, new(true, null, secondApp.Revision), default));
        var confirmed = await db.GraduationThesisProjects.AsNoTracking().SingleAsync(x => x.Id == second.ProjectId);
        Assert.Equal("Topic", confirmed.Title);
        Assert.Equal(teacher.Id, confirmed.AdvisorId);
        Assert.IsType<ConflictObjectResult>(await student2.WithdrawSelection(secondApp.Id, new(secondApp.Revision), default));

        Assert.IsType<NoContentResult>(await student1.ApplyTopic(first.ProjectId,
            new(await Revision(first.ProjectId), null, teacher.Id, "Custom topic", "My research proposal"), default));
        var custom = await Application(first.ProjectId);
        Assert.IsType<NoContentResult>(await advisor.AcceptSelection(custom.Id, new(true, null, custom.Revision), default));
        custom = await Application(first.ProjectId);
        Assert.IsType<NoContentResult>(await manager.ConfirmSelection(custom.Id, new(true, null, custom.Revision), default));
        Assert.Equal("Custom topic", (await db.GraduationThesisProjects.AsNoTracking().SingleAsync(x => x.Id == first.ProjectId)).Title);
        Assert.Equal(2, await db.ThesisAssignmentChanges.CountAsync());
        Assert.True(await db.Notifications.AnyAsync(x => x.UserId == first.UserId && x.LinkUrl == $"/graduation-theses?tab=student&selection={batch.Id}"));
        var notificationCount = await db.Notifications.CountAsync();
        Assert.IsType<ConflictObjectResult>(await manager.ConfirmSelection(custom.Id, new(true, null, custom.Revision), default));
        Assert.Equal(notificationCount, await db.Notifications.CountAsync());
        Assert.IsType<NoContentResult>(await manager.OpenBatch(batch.Id,
            new(await db.GraduationThesisBatches.Where(x => x.Id == batch.Id).Select(x => x.Revision).SingleAsync()), default));

        (Guid UserId, Guid ProjectId) AddStudent(string number)
        {
            var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = number, DisplayName = number, IsEnabled = true };
            var student = new Student { StudentNumber = number, Name = number, AdministrativeClassId = cls.Id, EnrollmentYear = 2026,
                UserId = user.Id, EnrollmentDate = new(2026, 9, 1) };
            var project = new GraduationThesisProject { BatchId = batch.Id, StudentId = student.Id, GraduationYear = 2030 };
            db.AddRange(user, student, project);
            return (user.Id, project.Id);
        }
        Task<Guid> Revision(Guid id) => db.GraduationThesisProjects.Where(x => x.Id == id).Select(x => x.Revision).SingleAsync();
        Task<ThesisSelectionApplication> Application(Guid projectId) => db.ThesisSelectionApplications.AsNoTracking()
            .Where(x => x.ProjectId == projectId).OrderByDescending(x => x.CreatedAt).FirstAsync();
        GraduationThesesController Controller(Guid uid, string roleName, Guid? collegeId = null) => new(db,
            new TestScope(new CurrentUserScope(uid, null, collegeId, collegeId.HasValue ? DataScope.College : DataScope.Self, new HashSet<string> { roleName })),
            new ConfigurationBuilder().Build(), new TestEnvironment(), NullLogger<GraduationThesesController>.Instance)
            { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
    }
}
