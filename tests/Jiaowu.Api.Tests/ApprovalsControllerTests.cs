using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using System.Text.Json;
using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using System.Globalization;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Attachments;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Jiaowu.Api.Tests;

public sealed class ApprovalsControllerTests
{
    [Fact]
    public async Task Pending_timeliness_reports_missing_holiday_years_only_when_enabled()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var setting = new SystemFeatureSetting { Key = "ApprovalTimeliness", IsEnabled = true };
        fixture.Db.AddRange(setting, new CourseExemption {
            StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "跨年申请",
            SubmittedAt = new DateTime(2026, 12, 31, 8, 0, 0, DateTimeKind.Utc)
        });
        await fixture.Db.SaveChangesAsync();
        var controller = new ApprovalsController(fixture.Db, new ManagerDataScope());
        var result = await controller.GetPending(1, 20, CancellationToken.None, type: "CourseExemption");
        var page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        var item = Assert.Single(page.Items);
        Assert.True(page.TimelinessEnabled);
        Assert.NotNull(item.DeadlineUtc);
        Assert.Equal(new[] { 2026, 2027 }, item.MissingHolidayYears);
        var target = await controller.GetPendingItem(item.Type, item.Id, default);
        var linked = Assert.IsType<ApprovalItem>(Assert.IsType<OkObjectResult>(target.Result).Value);
        Assert.Equal(item.DeadlineUtc, linked.DeadlineUtc);
        Assert.Equal(item.MissingHolidayYears, linked.MissingHolidayYears);

        setting.IsEnabled = false;
        await fixture.Db.SaveChangesAsync();
        result = await controller.GetPending(1, 20, CancellationToken.None, type: "CourseExemption");
        page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        item = Assert.Single(page.Items);
        Assert.False(page.TimelinessEnabled);
        Assert.Null(item.DeadlineUtc);
        Assert.Null(item.MissingHolidayYears);
    }
    [Fact]
    public async Task Development_migration_adds_stage_to_an_existing_review_event_table()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        await fixture.Db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ApprovalReviewEvents\" DROP COLUMN \"Stage\"");
        var migrator = new DevelopmentSqliteMigrator(fixture.Db, NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();
        fixture.Db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "GradeModification", ApprovalId = Guid.NewGuid(), ReviewerUserId = Guid.NewGuid(), ReviewedAt = DateTime.UtcNow, Approved = true, Stage = "college" });
        await fixture.Db.SaveChangesAsync();
        Assert.Equal("college", (await fixture.Db.ApprovalReviewEvents.AsNoTracking().SingleAsync()).Stage);
    }
    [Fact]
    public async Task Leave_review_saves_decision_event_and_rejects_duplicate_review()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var leave = new StudentLeave { StudentId = fixture.Student.Id, Reason = "事假", StartAt = DateTime.UtcNow, EndAt = DateTime.UtcNow.AddDays(1) };
        fixture.Db.StudentLeaves.Add(leave);
        await fixture.Db.SaveChangesAsync();
        var scope = new ManagerDataScope();
        var controller = new StudentLeavesController(fixture.Db, scope);
        Assert.IsType<NoContentResult>(await controller.Review(leave.Id, new ReviewStudentLeaveRequest(false, "材料不全"), CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await controller.Review(leave.Id, new ReviewStudentLeaveRequest(true, null), CancellationToken.None));
        var decision = await fixture.Db.ApprovalReviewEvents.AsNoTracking().SingleAsync(x => x.Type == "StudentLeave" && x.ApprovalId == leave.Id);
        Assert.False(decision.Approved);
        Assert.Equal("材料不全", decision.Comment);
        var saved = await fixture.Db.StudentLeaves.AsNoTracking().SingleAsync(x => x.Id == leave.Id);
        Assert.Equal(saved.ReviewedAt, decision.ReviewedAt);
        Assert.Equal(saved.ReviewedByUserId, decision.ReviewerUserId);
        Assert.Equal(saved.ReviewComment, decision.Comment);
        Assert.Equal(scope.Current.UserId, decision.ReviewerUserId);
    }
    [Fact]
    public async Task Audit_supports_all_types_and_enforces_college_scope_for_list_and_detail()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var request = new CourseExemption { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "申请", Status = ApprovalStatus.Approved, ReviewedAt = DateTime.UtcNow };
        fixture.Db.CourseExemptions.Add(request);
        var actor = new ApplicationUser { Id = Guid.NewGuid(), UserName = "audit-reviewer", DisplayName = "审核人" };
        fixture.Db.Users.Add(actor);
        fixture.Db.ApprovalReviewEvents.Add(new ApprovalReviewEvent { Type = "CourseExemption", ApprovalId = request.Id, ReviewerUserId = actor.Id, ReviewedAt = DateTime.UtcNow, Approved = true, Comment = "同意", Stage = "college" });
        await fixture.Db.SaveChangesAsync();
        var own = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var other = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        var list = await own.Audit("CourseExemption", ct: CancellationToken.None);
        var page = Assert.IsType<ApprovalAuditPage>(Assert.IsType<OkObjectResult>(list.Result).Value);
        Assert.Equal("Approved", Assert.Single(page.Items).Status);
        var detail = await own.AuditDetail("CourseExemption", request.Id, null, CancellationToken.None);
        var eventRow = Assert.Single(Assert.IsType<ApprovalAuditDetail>(Assert.IsType<OkObjectResult>(detail.Result).Value).Events);
        Assert.Equal("审核人", eventRow.ActorName);
        Assert.Equal("college", eventRow.Stage);
        Assert.IsType<NotFoundResult>((await other.AuditDetail("CourseExemption", request.Id, null, CancellationToken.None)).Result);
        Assert.Empty(Assert.IsType<ApprovalAuditPage>(Assert.IsType<OkObjectResult>((await other.Audit("CourseExemption", ct: CancellationToken.None)).Result).Value).Items);
        Assert.IsType<ForbidResult>((await new ApprovalsController(fixture.Db, new MissingCollegeDataScope()).Audit("CourseExemption", ct: CancellationToken.None)).Result);

        var dorm = new DormitoryApplication { StudentId = fixture.Student.Id, Reason = "申请退宿", Type = DormitoryApplicationType.Checkout };
        fixture.Db.DormitoryApplications.Add(dorm);
        await fixture.Db.SaveChangesAsync();
        var specialist = new ApprovalsController(fixture.Db, new SpecialistDataScope(Guid.NewGuid(), null, [SystemRoles.DormitoryAdmin]));
        var dormPage = Assert.IsType<ApprovalAuditPage>(Assert.IsType<OkObjectResult>((await specialist.Audit("DormitoryApplication", ct: CancellationToken.None)).Result).Value);
        Assert.Equal(dorm.Id, Assert.Single(dormPage.Items).Id);
        Assert.IsType<OkObjectResult>((await specialist.AuditDetail("DormitoryApplication", dorm.Id, null, CancellationToken.None)).Result);
        Assert.IsType<ForbidResult>((await specialist.Audit("CourseExemption", ct: CancellationToken.None)).Result);
        Assert.IsType<ForbidResult>((await specialist.AuditDetail("CourseExemption", request.Id, null, CancellationToken.None)).Result);
        var studentAffairs = new ApprovalsController(fixture.Db, new SpecialistDataScope(Guid.NewGuid(), null, [SystemRoles.StudentAffairsAdmin]));
        Assert.IsType<OkObjectResult>((await studentAffairs.Audit("AssessmentAppeal", ct: CancellationToken.None)).Result);
        Assert.IsType<ForbidResult>((await studentAffairs.Audit("DormitoryApplication", ct: CancellationToken.None)).Result);

        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "异动", State = StudentStatusChangeState.CounselorApproved };
        fixture.Db.StudentStatusChanges.Add(change);
        fixture.Db.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent { StudentStatusChangeId = change.Id, ActorUserId = actor.Id, OccurredAt = DateTime.UtcNow, FromState = StudentStatusChangeState.Submitted, ToState = StudentStatusChangeState.CounselorApproved });
        await fixture.Db.SaveChangesAsync();
        var statusDetail = await own.AuditDetail("StudentStatusChange", change.Id, null, CancellationToken.None);
        Assert.Equal("CounselorApproved", Assert.Single(Assert.IsType<ApprovalAuditDetail>(Assert.IsType<OkObjectResult>(statusDetail.Result).Value).Events).Action);

        foreach (var type in new[] { "DeferredExam", "CourseSubstitution", "StudentLeave", "StudentStatusChange", "StudentDiscipline", "DormitoryApplication", "AssessmentDeclaration", "AssessmentAppeal", "GradeModification", "CourseAdjustment", "TeacherCourseApplication", "GradeSheet", "GradeSubmissionBatch", "ExperimentGradeSheet", "GradeAppeal", "AttendanceAppeal", "ClassroomReservation", "CampusRegistration", "TeachingImprovement", "GraduationClearance" })
            Assert.IsType<OkObjectResult>((await own.Audit(type, ct: CancellationToken.None)).Result);
    }
    [Fact]
    public async Task Notification_targets_enforce_reviewer_scope_and_pending_status()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var campus = new Campus { Code = "N-C", Name = "校区" };
        var building = new Building { Code = "N-B", Name = "教学楼", CampusId = campus.Id };
        var room = new Classroom { Code = "N-R", Name = "教室", BuildingId = building.Id };
        var reservation = new ClassroomReservation { ApplicantUserId = fixture.Student.UserId!.Value, ApplicantName = fixture.Student.Name, ApplicantCollegeId = fixture.CurrentCourse.CollegeId, AcademicTermId = fixture.CurrentTerm.Id, ClassroomId = room.Id, Purpose = "活动", ContactPhone = "123456", Status = ClassroomReservationStatus.Submitted };
        var teacherUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "notice-teacher", DisplayName = "教师" };
        var teacher = new Teacher { TeacherNumber = "notice-teacher", Name = "教师", CollegeId = fixture.CurrentCourse.CollegeId, UserId = teacherUser.Id };
        fixture.CurrentTask.Teachers.Add(new TeachingTaskTeacher { TeacherId = teacher.Id });
        var attendance = new AttendanceSheet { TeachingTaskId = fixture.CurrentTask.Id, Name = "考勤", AttendanceDate = DateTime.UtcNow, Records = [new AttendanceRecord { StudentId = fixture.Student.Id, AppealStatus = AttendanceAppealStatus.Pending, AppealReason = "申诉" }] };
        fixture.Db.AddRange(campus, building, room, reservation, teacherUser, teacher, attendance);
        await fixture.Db.SaveChangesAsync();
        var college = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var otherCollege = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<OkObjectResult>((await college.GetPendingItem("ClassroomReservation", reservation.Id, CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>((await otherCollege.GetPendingItem("ClassroomReservation", reservation.Id, CancellationToken.None)).Result);
        var owner = new ApprovalsController(fixture.Db, new TeacherDataScope(teacherUser.Id));
        var other = new ApprovalsController(fixture.Db, new TeacherDataScope(Guid.NewGuid()));
        var found = await owner.GetPendingItem("AttendanceAppeal", fixture.Student.Id, CancellationToken.None, attendance.Id);
        Assert.Equal(attendance.Id, Assert.IsType<ApprovalItem>(Assert.IsType<OkObjectResult>(found.Result).Value).SecondaryId);
        Assert.IsType<NotFoundResult>((await other.GetPendingItem("AttendanceAppeal", fixture.Student.Id, CancellationToken.None, attendance.Id)).Result);
        Assert.IsType<NotFoundResult>((await owner.GetPendingItem("AttendanceAppeal", fixture.Student.Id, CancellationToken.None)).Result);
        reservation.Status = ClassroomReservationStatus.Approved;
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>((await college.GetPendingItem("ClassroomReservation", reservation.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Pending_grade_batch_includes_its_sheet_for_navigation()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id };
        var batch = new GradeSubmissionBatch { GradeSheetId = sheet.Id, SubmittedByUserId = Guid.NewGuid(), Status = GradeSheetStatus.Submitted, SubmittedAt = DateTime.UtcNow };
        fixture.Db.AddRange(sheet, batch);
        await fixture.Db.SaveChangesAsync();
        var response = await new ApprovalsController(fixture.Db, new ManagerDataScope()).GetPending(1, 20, CancellationToken.None, type: "GradeSubmissionBatch");
        var page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(sheet.Id, Assert.Single(page.Items).SecondaryId);

        var manager = new ApprovalsController(fixture.Db, new ManagerDataScope());
        var other = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        const string type = "GradeSubmissionBatch";
        Assert.IsType<NotFoundResult>((await other.GetPendingItem(type, batch.Id, default, sheet.Id)).Result);
        Assert.IsType<NotFoundResult>((await manager.GetPendingItem(type, batch.Id, default, Guid.NewGuid())).Result);
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "zh-CN", "en-US", "zh-CN" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                var target = await manager.GetPendingItem(type, batch.Id, default, sheet.Id);
                var linked = Assert.IsType<ApprovalItem>(Assert.IsType<OkObjectResult>(target.Result).Value);
                Assert.Equal(culture == "en-US" ? "Partial grade review" : "部分成绩审核", linked.Label);
                Assert.Equal(sheet.Id, linked.SecondaryId);
                Assert.Contains(fixture.CurrentCourse.Name, linked.Title);
            }
        }
        finally { CultureInfo.CurrentUICulture = original; }
        batch.Status = GradeSheetStatus.Published;
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>((await manager.GetPendingItem(type, batch.Id, default)).Result);
    }

    [Fact]
    public async Task Pending_grade_appeals_do_not_escape_a_missing_college_scope()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var record = new GradeRecord { StudentId = fixture.Student.Id };
        fixture.Db.GradeSheets.Add(new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Records = [record] });
        fixture.Db.GradeAppeals.Add(new GradeAppeal { StudentId = fixture.Student.Id, GradeRecordId = record.Id, Reason = "成绩有误" });
        await fixture.Db.SaveChangesAsync();
        var result = await new ApprovalsController(fixture.Db, new MissingCollegeDataScope()).GetPending(1, 20, CancellationToken.None, type: "GradeAppeal");
        var page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task Reviewed_includes_discipline_reviews_and_receiving_decisions_once()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var scope = new ManagerDataScope();
        var userId = scope.Current.UserId;
        var now = DateTime.UtcNow;
        var discipline = new StudentDiscipline { StudentId = fixture.Student.Id, DisciplineType = "警告", Facts = "事实", Basis = "依据", DecisionNumber = "1", DecisionAuthority = "学院", DecisionDate = DateOnly.FromDateTime(DateTime.Today), EffectiveDate = DateOnly.FromDateTime(DateTime.Today), CreatedByUserId = userId };
        var accepted = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "转专业", ReceivingCollegeReviewerId = userId, ReceivingCollegeReviewedAt = now, ReceivingCollegeReviewComment = "同意接收" };
        var rejected = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "转专业", ReceivingCollegeReviewerId = userId, ReceivingCollegeReviewedAt = now.AddMinutes(-1), ReceivingCollegeReviewComment = "不同意" };
        fixture.Db.AddRange(discipline, accepted, rejected);
        fixture.Db.StudentDisciplineEvents.AddRange(
            new StudentDisciplineEvent { StudentDisciplineId = discipline.Id, ActorUserId = userId, OccurredAt = now.AddMinutes(-2), FromState = StudentDisciplineState.Submitted, ToState = StudentDisciplineState.CollegeApproved },
            new StudentDisciplineEvent { StudentDisciplineId = discipline.Id, ActorUserId = userId, OccurredAt = now.AddMinutes(-3), FromState = StudentDisciplineState.Draft, ToState = StudentDisciplineState.Submitted });
        fixture.Db.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent { StudentStatusChangeId = rejected.Id, ActorUserId = userId, OccurredAt = now.AddMinutes(-1), FromState = StudentStatusChangeState.CollegeApproved, ToState = StudentStatusChangeState.Rejected });
        await fixture.Db.SaveChangesAsync();
        var result = await new ApprovalsController(fixture.Db, scope).GetReviewed();
        var page = Assert.IsType<ApprovalReviewedResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(3, page.Total);
        Assert.True(Assert.Single(page.Items, x => x.Id == accepted.Id).Approved);
        Assert.Single(page.Items, x => x.Id == rejected.Id);
        Assert.True(Assert.Single(page.Items, x => x.Id == discipline.Id).Approved);
    }

    [Fact]
    public async Task Reviewed_list_returns_only_current_reviewers_records_in_review_time_order()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var scope = new ManagerDataScope();
        var now = DateTime.UtcNow;
        fixture.Db.CourseExemptions.Add(new CourseExemption { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "one", Status = ApprovalStatus.Approved, ReviewedByUserId = scope.Current.UserId, ReviewedAt = now.AddMinutes(-2) });
        fixture.Db.CourseSubstitutions.Add(new CourseSubstitution { StudentId = fixture.Student.Id, OriginalCourseId = fixture.CurrentCourse.Id, SubstituteCourseId = fixture.SubstituteCourse.Id, Reason = "other", Status = ApprovalStatus.Approved, ReviewedByUserId = Guid.NewGuid(), ReviewedAt = now });
        fixture.Db.GradeSheets.Add(new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Approved, ReviewedAt = now });
        fixture.Db.DeferredExams.Add(new DeferredExam { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "two", Status = ApprovalStatus.Rejected, ReviewedByUserId = scope.Current.UserId, ReviewedAt = now.AddMinutes(-1), ReviewComment = "退回" });
        await fixture.Db.SaveChangesAsync();
        var controller = new ApprovalsController(fixture.Db, scope);
        var response = Assert.IsType<OkObjectResult>((await controller.GetReviewed(1, 1)).Result);
        var page = Assert.IsType<ApprovalReviewedResult>(response.Value);
        Assert.Equal(2, page.Total);
        Assert.Equal("DeferredExam", Assert.Single(page.Items).Type);
        response = Assert.IsType<OkObjectResult>((await controller.GetReviewed(2, 1)).Result);
        Assert.Equal("CourseExemption", Assert.Single(Assert.IsType<ApprovalReviewedResult>(response.Value).Items).Type);
    }

    [Fact]
    public async Task Reviewed_pages_distinguish_events_on_the_same_request_at_the_same_time()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var scope = new ManagerDataScope();
        var controller = new ApprovalsController(fixture.Db, scope);
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id };
        var timestamp = DateTime.UtcNow;
        ApprovalReviewEvent Review(int number) => new()
        {
            Id = Guid.Parse($"00000000-0000-0000-0000-{number:D12}"),
            ApprovalId = sheet.Id, ReviewerUserId = scope.Current.UserId,
            Type = "GradeSheet", ReviewedAt = timestamp, Comment = $"review-{number}"
        };
        fixture.Db.AddRange(sheet, Review(2), Review(1));
        await fixture.Db.SaveChangesAsync();
        for (var number = 1; number <= 2; number++)
        {
            var result = await controller.GetReviewed(number, 1);
            var page = Assert.IsType<ApprovalReviewedResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
            Assert.Equal(2, page.Total);
            Assert.Equal($"review-{number}", Assert.Single(page.Items).Comment);
        }
    }

    [Fact]
    public async Task Reviewed_paging_preserves_equal_time_type_order_and_total()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var scope = new ManagerDataScope();
        var now = DateTime.UtcNow;
        fixture.Db.CourseExemptions.Add(new CourseExemption { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "one", Status = ApprovalStatus.Approved, ReviewedByUserId = scope.Current.UserId, ReviewedAt = now });
        fixture.Db.DeferredExams.Add(new DeferredExam { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "two", Status = ApprovalStatus.Approved, ReviewedByUserId = scope.Current.UserId, ReviewedAt = now.AddMinutes(-1) });
        fixture.Db.CourseAdjustments.Add(new CourseAdjustment { TeachingTaskId = fixture.CurrentTask.Id, ApplicantUserId = fixture.Student.UserId!.Value, ReviewedByUserId = scope.Current.UserId, ReviewedAt = now });
        await fixture.Db.SaveChangesAsync();
        var controller = new ApprovalsController(fixture.Db, scope);
        var expected = new[] { "CourseAdjustment", "CourseExemption", "DeferredExam" };
        for (var pageNumber = 1; pageNumber <= expected.Length; pageNumber++)
        {
            var result = Assert.IsType<OkObjectResult>((await controller.GetReviewed(pageNumber, 1)).Result);
            var page = Assert.IsType<ApprovalReviewedResult>(result.Value);
            Assert.Equal(3, page.Total);
            Assert.Equal(expected[pageNumber - 1], Assert.Single(page.Items).Type);
        }
    }

    [Fact]
    public async Task Personal_approval_queries_require_a_linked_student_and_only_show_published_grades()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var missing = new ApprovalsController(db, new StudentDataScope(Guid.NewGuid()));
        foreach (var result in new[]
        {
            await missing.GetMyExemptions(default), await missing.GetMyDeferred(default),
            await missing.GetMySubstitutions(default), await missing.GetMyGrades(default),
            await missing.GetMyEnrolledCourses(default)
        })
            Assert.IsType<ConflictObjectResult>(result);

        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id };
        var grade = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id, TotalScore = 85 };
        var exemption = new CourseExemption { TeachingTaskId = fixture.CurrentTask.Id, StudentId = fixture.Student.Id, Reason = "Exempt" };
        var deferred = new DeferredExam { TeachingTaskId = fixture.CurrentTask.Id, StudentId = fixture.Student.Id, Reason = "Defer" };
        var substitution = new CourseSubstitution
        {
            OriginalCourseId = fixture.CurrentCourse.Id, SubstituteCourseId = fixture.SubstituteCourse.Id,
            StudentId = fixture.Student.Id, Reason = "Substitute"
        };
        db.AddRange(sheet, grade, exemption, deferred, substitution);
        await db.SaveChangesAsync();

        static List<T> Rows<T>(ActionResult result) => Assert.IsType<List<T>>(Assert.IsType<OkObjectResult>(result).Value);
        var mine = fixture.Controller;
        Assert.Equal(exemption.Id, Assert.Single(Rows<StudentCourseApplicationRecord>(await mine.GetMyExemptions(default))).Id);
        Assert.Equal(deferred.Id, Assert.Single(Rows<StudentCourseApplicationRecord>(await mine.GetMyDeferred(default))).Id);
        Assert.Equal(substitution.Id, Assert.Single(Rows<StudentCourseSubstitutionRecord>(await mine.GetMySubstitutions(default))).Id);
        Assert.Empty(Rows<StudentApprovalGradeOption>(await mine.GetMyGrades(default)));
        grade.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Equal(85m, Assert.Single(Rows<StudentApprovalGradeOption>(await mine.GetMyGrades(default))).TotalScore);
    }

    [Fact]
    public async Task Archive_update_conflict_preserves_settings_and_returns_message()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var controller = new ApprovalArchiveSettingsController(db);
        Assert.IsType<NoContentResult>(await controller.Put("StudentLeave", new(["original"]), default));
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER stale_archive BEFORE UPDATE ON ApprovalArchiveSettings
            BEGIN SELECT RAISE(IGNORE); END;
            """);

        var result = Assert.IsType<ConflictObjectResult>(await controller.Put("StudentLeave", new(["revision"]), default));
        var message = JsonSerializer.SerializeToElement(result.Value).GetProperty("message").GetString();
        Assert.False(string.IsNullOrWhiteSpace(message));
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(new[] { "original" }, await ApprovalArchiveSettingsController.ReadAsync(db, "StudentLeave", default));
    }

    [Fact]
    public async Task Archive_departments_are_persisted_per_type_and_can_be_cleared()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var controller = new ApprovalArchiveSettingsController(fixture.Db);
        Assert.IsType<NoContentResult>(await controller.Put("StudentLeave", new([" 学院 ", "教务处", "学院"]), CancellationToken.None));
        Assert.Equal(new[] { "学院", "教务处" }, await ApprovalArchiveSettingsController.ReadAsync(fixture.Db, "StudentLeave", CancellationToken.None));
        Assert.Empty(await ApprovalArchiveSettingsController.ReadAsync(fixture.Db, "DeferredExam", CancellationToken.None));
        var list = Assert.IsType<ApprovalArchiveDepartments[]>(Assert.IsType<OkObjectResult>(await controller.List(default)).Value);
        Assert.Equal(ApprovalArchiveSettingsController.Types, list.Select(x => x.Type));
        Assert.Equal(new[] { "学院", "教务处" }, list.Single(x => x.Type == "StudentLeave").Departments);
        Assert.Empty(list.Single(x => x.Type == "DeferredExam").Departments);
        Assert.IsType<BadRequestObjectResult>(await controller.Put("StudentLeave", new([new string('x', 101)]), default));
        Assert.IsType<NotFoundResult>(await controller.Put("Unknown", new([]), default));
        Assert.IsType<NotFoundResult>(await controller.Put("Unknown", new([]), CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.Put("StudentLeave", new([new string('甲', 101)]), CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.Put("StudentLeave", new([]), CancellationToken.None));
        Assert.Empty(await ApprovalArchiveSettingsController.ReadAsync(fixture.Db, "StudentLeave", CancellationToken.None));
    }

    [Fact]
    public async Task Dormitory_form_includes_review_comments_and_restricts_access()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var item = new DormitoryApplication { StudentId = fixture.Student.Id, Type = DormitoryApplicationType.Transfer,
            Reason = "申请调宿", Status = DormitoryApplicationStatus.Approved, CounselorComment = "辅导员同意",
            CounselorReviewedAt = DateTime.UtcNow.AddMinutes(-1), CounselorReviewedByUserId = fixture.Student.UserId,
            FinalComment = "宿管同意", FinalReviewedAt = DateTime.UtcNow, FinalReviewedByUserId = fixture.Student.UserId };
        fixture.Db.DormitoryApplications.Add(item);
        await fixture.Db.SaveChangesAsync();
        var settings = new ApprovalArchiveSettingsController(fixture.Db);
        Assert.IsType<NoContentResult>(await settings.Put("DormitoryApplication", new(["学生处", "宿舍管理中心"]), CancellationToken.None));
        var applicant = new ApprovalsController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var file = Assert.IsType<FileContentResult>(await applicant.DownloadApprovalForm("DormitoryApplication", item.Id, CancellationToken.None));
        using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false);
        var text = doc.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains("申请调宿", text);
        Assert.Contains("辅导员同意", text);
        Assert.Contains("宿管同意", text);
        Assert.Contains("存档部门：学生处、宿舍管理中心", text);
        Assert.Contains("测试学生", text);
        var outsider = new ApprovalsController(fixture.Db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.DownloadApprovalForm("DormitoryApplication", item.Id, CancellationToken.None));
    }

    [Fact]
    public void Approval_form_centers_labels_and_short_values_but_left_aligns_comments()
    {
        var bytes = Jiaowu.Api.Infrastructure.Approvals.ApprovalFormWordGenerator.Generate("示例大学", "ApprovalForms.Titles.StudentStatusChange",
            [("ApprovalForms.Fields.Name", "张同学"), ("ApprovalForms.Fields.StudentNumber", "20260001"), ("ApprovalForms.Fields.Reason", "申请休学"), ("ApprovalForms.Fields.CounselorApproved", "同意申请")], DateTimeOffset.UtcNow);
        using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(bytes), false);
        var cells = doc.MainDocumentPart!.Document!.Body!.Descendants<DocumentFormat.OpenXml.Wordprocessing.TableCell>().ToList();
        Assert.Contains("存档部门：", doc.MainDocumentPart.Document.Body.InnerText);
        DocumentFormat.OpenXml.Wordprocessing.JustificationValues? Alignment(int index) => cells[index].GetFirstChild<DocumentFormat.OpenXml.Wordprocessing.Paragraph>()!.ParagraphProperties!.Justification!.Val!.Value;
        Assert.Equal(DocumentFormat.OpenXml.Wordprocessing.JustificationValues.Center, Alignment(0));
        Assert.Equal(DocumentFormat.OpenXml.Wordprocessing.JustificationValues.Center, Alignment(1));
        Assert.Equal(DocumentFormat.OpenXml.Wordprocessing.JustificationValues.Center, Alignment(2));
        Assert.Equal(DocumentFormat.OpenXml.Wordprocessing.JustificationValues.Center, Alignment(4));
        Assert.Equal(DocumentFormat.OpenXml.Wordprocessing.JustificationValues.Left, Alignment(5));
        Assert.Equal(DocumentFormat.OpenXml.Wordprocessing.JustificationValues.Center, Alignment(6));
        Assert.Equal(DocumentFormat.OpenXml.Wordprocessing.JustificationValues.Left, Alignment(7));
    }

    [Fact]
    public async Task Status_change_form_shows_saved_stages_and_denies_other_students()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "申请休学",
            State = StudentStatusChangeState.CollegeApproved };
        var first = new StudentStatusChangeEvent { StudentStatusChangeId = change.Id, FromState = StudentStatusChangeState.Submitted,
            ToState = StudentStatusChangeState.CounselorApproved, ActorUserId = fixture.Student.UserId!.Value, OccurredAt = DateTime.UtcNow.AddMinutes(-2), Comment = "辅导员意见" };
        var second = new StudentStatusChangeEvent { StudentStatusChangeId = change.Id, FromState = StudentStatusChangeState.CounselorApproved,
            ToState = StudentStatusChangeState.CollegeApproved, ActorUserId = fixture.Student.UserId.Value, OccurredAt = DateTime.UtcNow.AddMinutes(-1), Comment = "学院意见" };
        fixture.Db.AddRange(change, first, second);
        await fixture.Db.SaveChangesAsync();
        var student = new ApprovalsController(fixture.Db, new StudentDataScope(fixture.Student.UserId.Value));
        var file = Assert.IsType<FileContentResult>(await student.DownloadApprovalForm("StudentStatusChange", change.Id, CancellationToken.None));
        using var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false);
        var text = word.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains("辅导员意见", text);
        Assert.Contains("学院意见", text);
        Assert.Contains("测试学生", text);
        var outsider = new ApprovalsController(fixture.Db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.DownloadApprovalForm("StudentStatusChange", change.Id, CancellationToken.None));
        fixture.Db.StudentStatusChangeEvents.Remove(first);
        await fixture.Db.SaveChangesAsync();
        var legacyFile = Assert.IsType<FileContentResult>(await student.DownloadApprovalForm("StudentStatusChange", change.Id, CancellationToken.None));
        using var legacy = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(legacyFile.FileContents), false);
        Assert.Contains("历史审核记录不完整", legacy.MainDocumentPart!.Document!.Body!.InnerText);
    }

    [Fact]
    public async Task Student_leave_word_form_includes_review_and_respects_access_scope()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var leave = new StudentLeave { StudentId = fixture.Student.Id, Type = StudentLeaveType.Sick,
            StartAt = DateTime.UtcNow, EndAt = DateTime.UtcNow.AddDays(1), Reason = "需要休息",
            Status = StudentLeaveStatus.Approved, ReviewComment = "同意请假", ReviewedAt = DateTime.UtcNow };
        fixture.Db.StudentLeaves.Add(leave);
        await fixture.Db.SaveChangesAsync();
        var student = new StudentLeavesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value), new BrandingOptions { InstitutionName = "示例大学" });
        var file = Assert.IsType<FileContentResult>(await student.DownloadForm(leave.Id, CancellationToken.None));
        using var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false);
        Assert.Contains("需要休息", word.MainDocumentPart!.Document!.Body!.InnerText);
        Assert.Contains("同意请假", word.MainDocumentPart.Document.Body.InnerText);
        var outsider = new StudentLeavesController(fixture.Db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.DownloadForm(leave.Id, CancellationToken.None));
        var manager = new StudentLeavesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<FileContentResult>(await manager.DownloadForm(leave.Id, CancellationToken.None));
        var otherCollege = new StudentLeavesController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await otherCollege.DownloadForm(leave.Id, CancellationToken.None));
    }

    [Fact]
    public void Course_review_scope_and_role_filters_translate_with_mysql()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;").Options);
        var access = new Jiaowu.Api.Modules.Approvals.Application.CourseApprovalAccess(
            db, new CollegeDataScope(Guid.NewGuid()).Current);
        foreach (var sql in new[] { access.Pending(access.Exemptions).ToQueryString(),
                     access.Pending(access.Deferred).ToQueryString(), access.Pending(access.Substitutions).ToQueryString() })
        {
            Assert.Contains("CollegeId", sql);
            Assert.Contains("ReviewerRoleSnapshot", sql);
            Assert.Contains("Status", sql);
        }
    }

    [Fact]
    public async Task Pending_course_list_and_deep_link_share_localized_details_and_role_snapshot()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var request = new DeferredExam { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id,
            ReviewerRoleSnapshot = SystemRoles.AcademicAdmin, Reason = "original" };
        fixture.Db.Add(request);
        await fixture.Db.SaveChangesAsync();
        var college = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        Assert.IsType<NotFoundResult>((await college.GetPendingItem("DeferredExam", request.Id, default)).Result);
        Assert.IsType<ForbidResult>(await college.ApproveDeferred(request.Id, default));
        var manager = new ApprovalsController(fixture.Db, new ManagerDataScope());
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "zh-CN", "en-US", "zh-CN" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                var page = await manager.GetPending(1, 20, default, type: "DeferredExam");
                var item = Assert.Single(Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(page.Result).Value).Items);
                var link = await manager.GetPendingItem("DeferredExam", request.Id, default);
                var detail = Assert.IsType<ApprovalItem>(Assert.IsType<OkObjectResult>(link.Result).Value);
                Assert.Equal(culture == "en-US" ? "Deferred exam" : "缓考", item.Label);
                Assert.Equal(item.Label, detail.Label);
                Assert.Equal(item.Title, detail.Title);
                Assert.Equal("original", detail.Desc);
            }
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public async Task Course_review_rolls_back_grade_and_event_when_notification_fails()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var request = new CourseExemption { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "test" };
        var sheet = new GradeSheet { TeachingTaskId = request.TeachingTaskId };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = request.StudentId, TotalScore = 82 };
        db.AddRange(request, sheet, record);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_review BEFORE INSERT ON Notifications
            BEGIN SELECT RAISE(ABORT, 'notification failure'); END;
            """);
        var manager = new ApprovalsController(db, new ManagerDataScope());
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => manager.ApproveExemption(request.Id, default));
        Assert.Contains("notification failure", error.InnerException?.Message);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(ApprovalStatus.Submitted, (await db.CourseExemptions.SingleAsync()).Status);
        Assert.Equal(82m, (await db.GradeRecords.SingleAsync()).TotalScore);
        Assert.Empty(await db.ApprovalReviewEvents.ToListAsync());
        Assert.Empty(await db.Notifications.ToListAsync());

        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_review");
        Assert.IsType<NoContentResult>(await manager.ApproveExemption(request.Id, default));
        Assert.IsType<ConflictObjectResult>(await manager.RejectExemption(request.Id, new ReviewBody("duplicate"), default));
        db.ChangeTracker.Clear();
        var applied = await db.GradeRecords.SingleAsync();
        Assert.Equal(GradeExamStatus.Exempt, applied.ExamStatus);
        Assert.Null(applied.TotalScore);
        var review = await db.ApprovalReviewEvents.SingleAsync();
        Assert.True(review.Approved);
        Assert.Equal(request.Id, review.ApprovalId);
        var message = await db.Notifications.Include(x => x.Translations).SingleAsync();
        Assert.Equal(fixture.Student.UserId, message.UserId);
        Assert.Equal("/approvals", message.LinkUrl);
        Assert.Contains(message.Translations, x => x.Culture == "en-US" && x.Title != message.Title);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Course_review_preserves_published_grades_and_allows_rejection(bool fullSheet)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id,
            Status = fullSheet ? GradeSheetStatus.Published : GradeSheetStatus.Draft };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id,
            TotalScore = 82, PublishedAt = fullSheet ? null : DateTime.UtcNow };
        var exemption = new CourseExemption { StudentId = record.StudentId, TeachingTaskId = sheet.TeachingTaskId, Reason = "test" };
        var deferred = new DeferredExam { StudentId = record.StudentId, TeachingTaskId = sheet.TeachingTaskId, Reason = "test" };
        db.AddRange(sheet, record, exemption, deferred);
        await db.SaveChangesAsync();
        var manager = new ApprovalsController(db, new ManagerDataScope());
        Assert.IsType<ConflictObjectResult>(await manager.ApproveExemption(exemption.Id, default));
        Assert.IsType<ConflictObjectResult>(await manager.ApproveDeferred(deferred.Id, default));
        Assert.Empty(await db.ApprovalReviewEvents.ToListAsync());
        Assert.Empty(await db.Notifications.ToListAsync());
        Assert.IsType<NoContentResult>(await manager.RejectDeferred(deferred.Id, new ReviewBody("  "), default));
        db.ChangeTracker.Clear();
        var unchanged = await db.GradeRecords.SingleAsync();
        Assert.Equal(82m, unchanged.TotalScore);
        Assert.Equal(GradeExamStatus.Normal, unchanged.ExamStatus);
        Assert.Equal(ApprovalStatus.Submitted, (await db.CourseExemptions.SingleAsync()).Status);
        Assert.Equal(ApprovalStatus.Rejected, (await db.DeferredExams.SingleAsync()).Status);
        Assert.False(string.IsNullOrWhiteSpace((await db.Notifications.SingleAsync()).Content));
    }

    [Fact]
    public async Task Competing_reviews_of_one_substitution_commit_one_decision_and_notification()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var request = new CourseSubstitution { StudentId = fixture.Student.Id, OriginalCourseId = fixture.CurrentCourse.Id,
            SubstituteCourseId = fixture.SubstituteCourse.Id, Reason = "test" };
        fixture.Db.Add(request);
        await fixture.Db.SaveChangesAsync();
        await WithApprovalSnapshotAsync(fixture, async options =>
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<ActionResult> Review(bool approve)
            {
                await using var db = new AppDbContext(options);
                var manager = new ApprovalsController(db, new ManagerDataScope());
                await start.Task;
                return approve ? await manager.ApproveSubstitution(request.Id, default)
                    : await manager.RejectSubstitution(request.Id, new ReviewBody("no"), default);
            }
            var approve = Review(true);
            var reject = Review(false);
            start.SetResult();
            var results = await Task.WhenAll(approve, reject);
            Assert.Single(results, x => x is NoContentResult);
            Assert.Single(results, x => x is ConflictObjectResult);
            await using var check = new AppDbContext(options);
            var decision = await check.ApprovalReviewEvents.SingleAsync();
            var saved = await check.CourseSubstitutions.SingleAsync();
            Assert.Equal(results[0] is NoContentResult, decision.Approved);
            Assert.Equal(decision.Approved ? ApprovalStatus.Approved : ApprovalStatus.Rejected, saved.Status);
            Assert.Equal(decision.ReviewerUserId, saved.ReviewedByUserId);
            Assert.Equal(decision.ReviewedAt, saved.ReviewedAt);
            Assert.Single(await check.Notifications.ToListAsync());
            Assert.Empty(await check.GradeRecords.ToListAsync());
        });
    }

    [Fact]
    public async Task Competing_applications_create_one_request_and_one_set_of_notifications()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        await AddCourseReviewersAsync(fixture);
        await WithApprovalSnapshotAsync(fixture, async options =>
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<ActionResult> Submit()
            {
                await using var db = new AppDbContext(options);
                var controller = new ApprovalsController(db, new StudentDataScope(fixture.Student.UserId!.Value));
                await start.Task;
                return await controller.ApplyExemption(new ExemptionRequest(fixture.CurrentTask.Id, "test"), default);
            }
            var first = Submit();
            var second = Submit();
            start.SetResult();
            var results = await Task.WhenAll(first, second);
            Assert.Single(results, x => x is CreatedResult);
            Assert.Single(results, x => x is ConflictObjectResult);
            await using var check = new AppDbContext(options);
            Assert.Single(await check.CourseExemptions.ToListAsync());
            Assert.Equal(3, await check.Notifications.CountAsync());
        });
    }

    private static async Task WithApprovalSnapshotAsync(ApprovalFixture fixture, Func<DbContextOptions<AppDbContext>, Task> run)
    {
        var path = Path.Combine(Path.GetTempPath(), $"jiaowu-approval-{Guid.NewGuid():N}.sqlite");
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        try
        {
            await using (var snapshot = new SqliteConnection(connectionString))
            {
                await snapshot.OpenAsync();
                ((SqliteConnection)fixture.Db.Database.GetDbConnection()).BackupDatabase(snapshot);
            }
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options;
            await run(options);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + "-wal");
            File.Delete(path + "-shm");
        }
    }

    [Fact]
    public async Task Course_approvals_save_optional_approval_comments_for_word_forms()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var exemption = new CourseExemption { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "免修" };
        var deferred = new DeferredExam { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "缓考" };
        var substitution = new CourseSubstitution { StudentId = fixture.Student.Id, OriginalCourseId = fixture.CurrentCourse.Id, SubstituteCourseId = fixture.SubstituteCourse.Id, Reason = "替代" };
        fixture.Db.AddRange(exemption, deferred, substitution);
        await fixture.Db.SaveChangesAsync();
        var manager = new ApprovalsController(fixture.Db, new ManagerDataScope(), brandingOptions: new BrandingOptions { InstitutionName = "示例大学" });
        Assert.IsType<NoContentResult>(await manager.ApproveExemption(exemption.Id, CancellationToken.None, new ReviewBody("  同意免修  ")));
        Assert.IsType<NoContentResult>(await manager.ApproveDeferred(deferred.Id, CancellationToken.None, new ReviewBody("同意缓考")));
        Assert.IsType<NoContentResult>(await manager.ApproveSubstitution(substitution.Id, CancellationToken.None, new ReviewBody("同意替代")));
        foreach (var (type, id, expected) in new[] { ("CourseExemption", exemption.Id, "同意免修"), ("DeferredExam", deferred.Id, "同意缓考"), ("CourseSubstitution", substitution.Id, "同意替代") })
        {
            var file = Assert.IsType<FileContentResult>(await manager.DownloadApprovalForm(type, id, CancellationToken.None));
            using var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false);
            Assert.Contains(expected, word.MainDocumentPart!.Document!.Body!.InnerText);
        }
    }

    [Fact]
    public void Word_form_footer_converts_download_time_to_beijing_time()
    {
        var timestamp = new DateTimeOffset(2026, 11, 20, 23, 59, 58, TimeSpan.Zero);
        var bytes = Jiaowu.Api.Infrastructure.Approvals.ApprovalFormWordGenerator.Generate("示例大学", "ApprovalForms.Titles.DeferredExam", [], timestamp);
        using var document = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(bytes), false);
        Assert.Contains("2026-11-21 07:59:58", Assert.Single(document.MainDocumentPart!.FooterParts).Footer!.InnerText);
    }

    [Fact]
    public void Word_form_translates_labels_and_keeps_submitted_values()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var bytes = Jiaowu.Api.Infrastructure.Approvals.ApprovalFormWordGenerator.Generate(
                "示例大学", "ApprovalForms.Titles.StudentLeave",
                [("ApprovalForms.Fields.Name", "张同学"), ("ApprovalForms.Fields.StudentNumber", "20260001")],
                DateTimeOffset.UtcNow);
            using var document = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(bytes), false);
            var body = document.MainDocumentPart!.Document!.Body!;
            Assert.Contains("Student leave application form", body.InnerText);
            Assert.Contains("Archive departments: Not configured", body.InnerText);
            var row = Assert.Single(body.Descendants<DocumentFormat.OpenXml.Wordprocessing.TableRow>());
            Assert.Equal(new[] { "Name", "张同学", "Student number", "20260001" }, row.Select(cell => cell.InnerText));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task Exemption_word_form_contains_application_and_is_limited_to_authorized_readers()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        fixture.CurrentCourse.Credits = 3.5m;
        fixture.CurrentCourse.TotalHours = 56;
        fixture.CurrentCourse.LectureHours = 40;
        fixture.CurrentCourse.PracticeHours = 16;
        var teacher = new Teacher { TeacherNumber = "FORM-01", Name = "授课教师甲", CollegeId = fixture.CurrentCourse.CollegeId };
        fixture.Db.AddRange(teacher, new TeachingTaskTeacher { TeachingTaskId = fixture.CurrentTask.Id, TeacherId = teacher.Id });
        var exemption = new CourseExemption
        {
            StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id,
            Reason = "测试申请理由", Status = ApprovalStatus.Rejected, ReviewComment = "测试审核意见",
            ReviewedAt = DateTime.UtcNow
        };
        fixture.Db.CourseExemptions.Add(exemption);
        await fixture.Db.SaveChangesAsync();
        var applicant = new ApprovalsController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value),
            brandingOptions: new BrandingOptions { InstitutionName = "示例大学" });
        var file = Assert.IsType<FileContentResult>(await applicant.DownloadApprovalForm("CourseExemption", exemption.Id, CancellationToken.None));
        using var stream = new MemoryStream(file.FileContents);
        using var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(stream, false);
        var text = word.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains(fixture.Student.Name, text);
        Assert.Contains("测试申请理由", text);
        Assert.Contains("测试审核意见", text);
        Assert.Contains(fixture.CurrentCourse.Code, text);
        Assert.Contains(fixture.CurrentTask.TaskNumber, text);
        Assert.Contains("3.5", text);
        Assert.Contains("56（理论 40，实践 16）", text);
        Assert.Contains("授课教师甲", text);
        Assert.Contains("示例大学", text);
        var footer = Assert.Single(word.MainDocumentPart.FooterParts);
        Assert.Contains("下载时间（北京时间）：", footer.Footer!.InnerText);
        Assert.Matches(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", footer.Footer.InnerText);
        var runs = word.MainDocumentPart.Document.Body.Descendants<DocumentFormat.OpenXml.Wordprocessing.Run>().ToList();
        Assert.Equal("方正小标宋简体", runs[0].RunProperties!.RunFonts!.EastAsia!.Value);
        Assert.Equal("44", runs[0].RunProperties!.FontSize!.Val!.Value);
        Assert.Equal("宋体", runs[1].RunProperties!.RunFonts!.EastAsia!.Value);
        Assert.Equal("36", runs[1].RunProperties!.FontSize!.Val!.Value);
        Assert.Equal("黑体", runs[2].RunProperties!.RunFonts!.EastAsia!.Value);
        Assert.Equal("32", runs[2].RunProperties!.FontSize!.Val!.Value);
        Assert.Equal("宋体", runs[3].RunProperties!.RunFonts!.EastAsia!.Value);
        Assert.Equal("28", runs[3].RunProperties!.FontSize!.Val!.Value);
        Assert.All(runs, run => Assert.Equal("Times New Roman", run.RunProperties!.RunFonts!.Ascii!.Value));
        var outsider = new ApprovalsController(fixture.Db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.DownloadApprovalForm("CourseExemption", exemption.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Attachment_policies_are_validated_and_isolated_by_approval_type()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var controller = new ApprovalAttachmentPoliciesController(fixture.Db);
        Assert.IsType<BadRequestObjectResult>(await controller.Put("StudentLeave", new(".pdf,../exe", 1024, 2), CancellationToken.None));
        Assert.IsType<BadRequestObjectResult>(await controller.Put("StudentLeave", new(".pdf", 104_857_601, 2), CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.Put("Unknown", new(".pdf", 1024, 2), CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.Put("StudentLeave", new(".PDF, .jpg,.pdf", 1024, 2), CancellationToken.None));
        var saved = await fixture.Db.ApprovalAttachmentPolicies.SingleAsync();
        Assert.Equal(".pdf,.jpg", saved.AllowedExtensions);
        Assert.Equal(1024, saved.MaxFileBytes);
        Assert.Equal(2, saved.MaxFileCount);
        Assert.Equal(10 * 1024 * 1024, ApprovalAttachmentPoliciesController.Default("DeferredExam").MaxFileBytes);
    }

    [Fact]
    public void Attachment_validation_checks_name_extension_size_and_count()
    {
        var policy = ApprovalAttachmentPoliciesController.Default("StudentLeave");
        Assert.Equal(AttachmentValidationError.None, ApprovalAttachmentValidation.Validate(policy, "证据.PDF", 1024, 0));
        Assert.Equal(AttachmentValidationError.InvalidName, ApprovalAttachmentValidation.Validate(policy, "../secret.pdf", 1024, 0));
        Assert.Equal(AttachmentValidationError.ExtensionNotAllowed, ApprovalAttachmentValidation.Validate(policy, "evidence.pdf.exe", 1024, 0));
        Assert.Equal(AttachmentValidationError.EmptyFile, ApprovalAttachmentValidation.Validate(policy, "evidence.pdf", 0, 0));
        Assert.Equal(AttachmentValidationError.FileTooLarge, ApprovalAttachmentValidation.Validate(policy, "evidence.pdf", policy.MaxFileBytes + 1, 0));
        Assert.Equal(AttachmentValidationError.TooManyFiles, ApprovalAttachmentValidation.Validate(policy, "evidence.pdf", 1, policy.MaxFileCount));
    }

    [Fact]
    public async Task Leave_attachments_are_saved_with_the_application_and_scoped_to_its_readers()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var directory = Path.Combine(Path.GetTempPath(), "jiaowu-attachment-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Attachments:LocalPath"] = directory }).Build();
            var environment = new AttachmentTestEnvironment { ContentRootPath = directory };
            var student = new StudentLeaveAttachmentsController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value), config, environment, NullLogger<StudentLeaveAttachmentsController>.Instance);
            var start = DateTimeOffset.UtcNow;
            var invalid = new FormFile(new MemoryStream([1]), 0, 1, "files", "proof.exe");
            Assert.IsType<BadRequestObjectResult>(await student.Create(new CreateLeaveWithAttachments { Type = StudentLeaveType.Sick, StartAt = start, EndAt = start.AddDays(1), Reason = "病假", Files = [invalid] }, CancellationToken.None));
            Assert.Empty(await fixture.Db.StudentLeaves.ToListAsync());
            Assert.Empty(Directory.GetFiles(directory));
            var file = new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "files", "proof.pdf");
            var result = await student.Create(new CreateLeaveWithAttachments { Type = StudentLeaveType.Sick, StartAt = start, EndAt = start.AddDays(1), Reason = "病假", Files = [file] }, CancellationToken.None);
            Assert.IsType<OkObjectResult>(result);
            var leave = await fixture.Db.StudentLeaves.SingleAsync();
            var attachment = await fixture.Db.ApprovalAttachments.SingleAsync();
            Assert.Equal(leave.Id, attachment.ApprovalId);
            Assert.True(File.Exists(Path.Combine(directory, attachment.StorageKey)));
            var outsider = new StudentLeaveAttachmentsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()), config, environment, NullLogger<StudentLeaveAttachmentsController>.Instance);
            Assert.IsType<NotFoundResult>(await outsider.List(leave.Id, CancellationToken.None));
            var manager = new StudentLeaveAttachmentsController(fixture.Db, new ManagerDataScope(), config, environment, NullLogger<StudentLeaveAttachmentsController>.Instance);
            Assert.IsType<OkObjectResult>(await manager.List(leave.Id, CancellationToken.None));
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();
            manager.ControllerContext = new ControllerContext { HttpContext = context };
            Assert.IsType<EmptyResult>(await manager.Download(leave.Id, attachment.Id, CancellationToken.None));
            Assert.Equal(new byte[] { 1, 2, 3 }, ((MemoryStream)context.Response.Body).ToArray());
        }
        finally { Directory.Delete(directory, true); }
    }

    private static async Task<(Guid College, Guid Academic, Guid Both, Guid Other)> AddCourseReviewersAsync(ApprovalFixture fixture)
    {
        var db = fixture.Db;
        var collegeRole = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.CollegeAdmin };
        var academicRole = new ApplicationRole { Id = Guid.NewGuid(), Name = SystemRoles.AcademicAdmin };
        var otherCollege = new College { Code = "OTHER", Name = "Other" };
        db.AddRange(collegeRole, academicRole, otherCollege);
        await db.SaveChangesAsync();
        Guid Add(string name, Guid? collegeId, bool enabled, params ApplicationRole[] roles)
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = name, NormalizedUserName = name.ToUpperInvariant(),
                DisplayName = name, CollegeId = collegeId, IsEnabled = enabled
            };
            db.Users.Add(user);
            foreach (var role in roles)
                db.UserRoles.Add(new() { UserId = user.Id, RoleId = role.Id });
            return user.Id;
        }
        var college = Add("college", fixture.CurrentCourse.CollegeId, true, collegeRole);
        var academic = Add("academic", null, true, academicRole);
        var both = Add("both", fixture.CurrentCourse.CollegeId, true, academicRole, collegeRole);
        var other = Add("outside", otherCollege.Id, true, collegeRole);
        Add("disabled", fixture.CurrentCourse.CollegeId, false, collegeRole);
        Add("unassigned", null, true, collegeRole);
        await db.SaveChangesAsync();
        return (college, academic, both, other);
    }

    [Fact]
    public void Course_application_eligibility_translates_with_mysql()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;").Options);
        var queries = new Jiaowu.Api.Modules.Approvals.Application.Queries.CourseApplicationQueries(db);
        var sql = queries.AvailableTasks(Guid.NewGuid()).Select(x => new { x.Course!.Name, x.Course.CollegeId }).ToQueryString();
        Assert.Contains("CourseEnrollments", sql);
        Assert.Contains("ScheduleEntries", sql);
        Assert.Contains("IsArchived", sql);
    }

    [Fact]
    public async Task Application_notifications_match_routing_scope_and_are_unique_per_account()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var reviewers = await AddCourseReviewersAsync(fixture);
        var request = new ExemptionRequest(fixture.CurrentTask.Id, "test");
        var manager = new ApprovalsController(db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await manager.UpdateWorkflowSetting(
            "DeferredExam", new ApprovalRouteSettingRequest(SystemRoles.CollegeAdmin), default));
        Assert.IsType<CreatedResult>(await fixture.Controller.ApplyExemption(request, default));
        Assert.IsType<ConflictObjectResult>(await fixture.Controller.ApplyExemption(request, default));
        var exemption = await db.CourseExemptions.SingleAsync();
        var messages = await db.Notifications.Include(x => x.Translations).ToListAsync();
        Assert.Equal(new[] { reviewers.College, reviewers.Academic, reviewers.Both }.Order(),
            messages.Select(x => x.UserId).Order());
        Assert.All(messages, message =>
        {
            Assert.Equal(NotificationCategory.Approval, message.Category);
            Assert.Equal($"/approvals?tab=pending&type=CourseExemption&id={exemption.Id}", message.LinkUrl);
            var english = Assert.Single(message.Translations, x => x.Culture == "en-US");
            Assert.Equal("Course exemption request", english.Title);
            Assert.Contains(fixture.CurrentCourse.Name, english.Content);
            Assert.Contains(fixture.Student.Name, english.Content);
        });
        Assert.IsType<CreatedResult>(await fixture.Controller.ApplyDeferred(request, default));
        var deferred = await db.DeferredExams.SingleAsync();
        Assert.Equal(SystemRoles.CollegeAdmin, deferred.ReviewerRoleSnapshot);
        var ids = await db.Notifications.Where(x => x.LinkUrl == $"/approvals?tab=pending&type=DeferredExam&id={deferred.Id}")
            .Select(x => x.UserId).ToListAsync();
        Assert.Equal(new[] { reviewers.College, reviewers.Both }.Order(), ids.Order());
    }

    [Fact]
    public async Task Failed_reviewer_notification_rolls_back_request_and_removes_staged_file()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        await AddCourseReviewersAsync(fixture);
        var directory = Directory.CreateTempSubdirectory("jiaowu-course-approval-");
        try
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Attachments:LocalPath"] = directory.FullName }).Build();
            var env = new AttachmentTestEnvironment { ContentRootPath = directory.FullName };
            CourseApplicationWithAttachments Form() => new()
            {
                TeachingTaskId = fixture.CurrentTask.Id, Reason = "test",
                Files = [new FormFile(new MemoryStream([1, 2]), 0, 2, "files", "proof.pdf")]
            };
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER fail_submission BEFORE INSERT ON Notifications
                BEGIN SELECT RAISE(ABORT, 'submission notification failure'); END;
                """);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => fixture.Controller.ApplyDeferredWithAttachments(
                Form(), config, env, NullLogger<ApprovalsController>.Instance, default));
            Assert.Contains("submission notification failure", error.InnerException?.Message);
            Assert.Empty(directory.GetFiles());
            Assert.Empty(await db.DeferredExams.ToListAsync());
            Assert.Empty(await db.ApprovalAttachments.ToListAsync());
            Assert.Empty(await db.Notifications.ToListAsync());

            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_submission");
            var closed = new ApprovalApplicationWindow { ApprovalType = "DeferredExam", EndsAtUtc = DateTime.UtcNow.AddMinutes(-1) };
            db.ApprovalApplicationWindows.Add(closed);
            await db.SaveChangesAsync();
            Assert.IsType<ConflictObjectResult>(await fixture.Controller.ApplyDeferredWithAttachments(
                Form(), config, env, NullLogger<ApprovalsController>.Instance, default));
            Assert.Empty(directory.GetFiles());
            Assert.Empty(await db.ApprovalAttachments.ToListAsync());
            db.ApprovalApplicationWindows.Remove(closed);
            await db.SaveChangesAsync();
            Assert.IsType<CreatedResult>(await fixture.Controller.ApplyDeferredWithAttachments(
                Form(), config, env, NullLogger<ApprovalsController>.Instance, default));
            Assert.IsType<ConflictObjectResult>(await fixture.Controller.ApplyDeferredWithAttachments(
                Form(), config, env, NullLogger<ApprovalsController>.Instance, default));
            var attachment = await db.ApprovalAttachments.SingleAsync();
            Assert.Equal(attachment.StorageKey, Assert.Single(directory.GetFiles()).Name);
            Assert.Equal((await db.DeferredExams.SingleAsync()).Id, attachment.ApprovalId);
        }
        finally
        {
            foreach (var file in directory.GetFiles()) file.Delete();
            directory.Delete();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Course_application_commit_retry_preserves_one_request_attachment_and_notification_set(bool afterCommit)
    {
        var failure = new CommitFailureInterceptor(afterCommit);
        await using var fixture = await ApprovalFixture.CreateAsync(commitFailure: failure);
        var reviewers = await AddCourseReviewersAsync(fixture);
        var directory = Directory.CreateTempSubdirectory("jiaowu-course-retry-");
        try
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["Attachments:LocalPath"] = directory.FullName }).Build();
            var env = new AttachmentTestEnvironment { ContentRootPath = directory.FullName };
            var form = new CourseApplicationWithAttachments
            {
                TeachingTaskId = fixture.CurrentTask.Id, Reason = "test",
                Files = [new FormFile(new MemoryStream([1, 2]), 0, 2, "files", "proof.pdf")]
            };
            failure.Armed = true;
            Assert.IsType<CreatedResult>(await fixture.Controller.ApplyDeferredWithAttachments(
                form, config, env, NullLogger<ApprovalsController>.Instance, default));
            Assert.Equal(1, failure.Failures);
            fixture.Db.ChangeTracker.Clear();
            var application = await fixture.Db.DeferredExams.SingleAsync();
            var attachment = await fixture.Db.ApprovalAttachments.SingleAsync();
            Assert.Equal(application.Id, attachment.ApprovalId);
            Assert.Equal(attachment.StorageKey, Assert.Single(directory.GetFiles()).Name);
            var messages = await fixture.Db.Notifications.AsNoTracking().ToListAsync();
            Assert.Equal(new[] { reviewers.College, reviewers.Academic, reviewers.Both }.Order(),
                messages.Select(x => x.UserId).Order());
            Assert.All(messages, message => Assert.Equal($"/approvals?tab=pending&type=DeferredExam&id={application.Id}", message.LinkUrl));
        }
        finally
        {
            foreach (var file in directory.GetFiles()) file.Delete();
            directory.Delete();
        }
    }

    [Fact]
    public async Task Course_applications_save_attachments_and_limit_access()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var directory = Path.Combine(Path.GetTempPath(), "jiaowu-attachment-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Attachments:LocalPath"] = directory }).Build();
            var environment = new AttachmentTestEnvironment { ContentRootPath = directory };
            CourseApplicationWithAttachments Form(string name) => new() { TeachingTaskId = fixture.CurrentTask.Id, Reason = "申请", Files = [new FormFile(new MemoryStream([1, 2]), 0, 2, "files", name)] };
            Assert.IsType<BadRequestObjectResult>(await fixture.Controller.ApplyExemptionWithAttachments(Form("invalid.exe"), config, environment, NullLogger<ApprovalsController>.Instance, CancellationToken.None));
            Assert.Empty(await fixture.Db.CourseExemptions.ToListAsync());
            Assert.IsType<CreatedResult>(await fixture.Controller.ApplyExemptionWithAttachments(Form("proof.pdf"), config, environment, NullLogger<ApprovalsController>.Instance, CancellationToken.None));
            Assert.IsType<CreatedResult>(await fixture.Controller.ApplyDeferredWithAttachments(Form("proof.jpg"), config, environment, NullLogger<ApprovalsController>.Instance, CancellationToken.None));
            var exemption = await fixture.Db.CourseExemptions.SingleAsync();
            var deferred = await fixture.Db.DeferredExams.SingleAsync();
            Assert.Equal(2, await fixture.Db.ApprovalAttachments.CountAsync());
            var applicant = new ApprovalAttachmentsController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value), config, environment);
            var outsider = new ApprovalAttachmentsController(fixture.Db, new StudentDataScope(Guid.NewGuid()), config, environment);
            Assert.IsType<OkObjectResult>(await applicant.List("CourseExemption", exemption.Id, CancellationToken.None));
            Assert.IsType<OkObjectResult>(await applicant.List("DeferredExam", deferred.Id, CancellationToken.None));
            Assert.IsType<NotFoundResult>(await outsider.List("CourseExemption", exemption.Id, CancellationToken.None));
            Assert.IsType<NotFoundResult>(await outsider.List("DeferredExam", deferred.Id, CancellationToken.None));
        }
        finally { Directory.Delete(directory, true); }
    }

    private sealed class AttachmentTestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Jiaowu.Api.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    [Fact]
    public async Task Student_leave_is_scoped_and_only_pending_requests_can_be_reviewed_or_withdrawn()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var student = new StudentLeavesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var start = DateTimeOffset.UtcNow;
        Assert.IsType<BadRequestObjectResult>(await student.Create(new(StudentLeaveType.Sick, start, start, "病假"), CancellationToken.None));
        Assert.IsType<OkObjectResult>(await student.Create(new(StudentLeaveType.Sick, start, start.AddDays(1), "病假"), CancellationToken.None));
        var leave = await fixture.Db.StudentLeaves.SingleAsync();
        var outsider = new StudentLeavesController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<ConflictObjectResult>(await outsider.Review(leave.Id, new(true, null), CancellationToken.None));
        var manager = new StudentLeavesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<BadRequestObjectResult>(await manager.Review(leave.Id, new(false, " "), CancellationToken.None));
        Assert.IsType<NoContentResult>(await manager.Review(leave.Id, new(true, "同意"), CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await student.Withdraw(leave.Id, CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await manager.Review(leave.Id, new(false, "重复审核"), CancellationToken.None));
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(StudentLeaveStatus.Approved, (await fixture.Db.StudentLeaves.SingleAsync()).Status);
    }
    [Fact]
    public async Task Staff_can_apply_for_student_within_scope_and_actor_is_recorded()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var managerScope = new CollegeDataScope(fixture.CurrentCourse.CollegeId);
        var controller = new StudentStatusChangesController(fixture.Db, managerScope);
        var response = await controller.CreateForStudent(fixture.Student.Id,
            new StudentStatusChangeRequest(StudentStatusChangeType.Suspension, "因特殊情况代学生申请休学", fixture.CurrentTerm.Id), CancellationToken.None);
        Assert.IsType<CreatedResult>(response);
        var change = await fixture.Db.StudentStatusChanges.SingleAsync();
        Assert.Equal(managerScope.Current.UserId, change.SubmittedByUserId);
        Assert.Equal(StudentStatusChangeState.Submitted, change.State);
        Assert.Equal(StudentStatus.Active, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
        var outsider = new StudentStatusChangesController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.CreateForStudent(fixture.Student.Id,
            new StudentStatusChangeRequest(StudentStatusChangeType.Suspension, "无权代办学生休学申请", fixture.CurrentTerm.Id), CancellationToken.None));
    }

    [Fact]
    public async Task Registry_correction_is_audited_and_rejects_students_with_teaching_links()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var manager = new ManagerDataScope();
        var controller = new StudentStatusChangesController(fixture.Db, manager);
        var request = new StudentStatusCorrectionRequest(StudentStatus.Active, fixture.Student.AdministrativeClassId,
            StudentStatus.Suspended, fixture.Student.AdministrativeClassId, "原始录入信息错误需要更正");
        Assert.IsType<ConflictObjectResult>(await controller.CorrectUnlinkedStudent(fixture.Student.Id, request, CancellationToken.None));
        Assert.Empty(await fixture.Db.StudentStatusChanges.ToListAsync());
        fixture.Db.TeachingTaskClasses.RemoveRange(await fixture.Db.TeachingTaskClasses.ToListAsync());
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await controller.CorrectUnlinkedStudent(fixture.Student.Id, request, CancellationToken.None));
        var recorded = await fixture.Db.StudentStatusChanges.SingleAsync();
        Assert.Equal(StudentStatusChangeType.DataCorrection, recorded.Type);
        Assert.Equal(manager.Current.UserId, recorded.SubmittedByUserId);
        Assert.Equal(StudentStatus.Suspended, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
        Assert.Equal(manager.Current.UserId, (await fixture.Db.StudentStatusChangeEvents.SingleAsync()).ActorUserId);
        Assert.IsType<ConflictObjectResult>(await controller.CorrectUnlinkedStudent(fixture.Student.Id, request, CancellationToken.None));
    }

    [Fact]
    public async Task Registry_correction_does_not_overwrite_a_student_with_an_issued_document()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        fixture.Db.TeachingTaskClasses.RemoveRange(await fixture.Db.TeachingTaskClasses.ToListAsync());
        fixture.Db.OfficialDocuments.Add(new OfficialDocument { StudentId = fixture.Student.Id,
            DocumentNumber = "DOC-1", VerificationCodeHash = "hash", IssuedByUserId = fixture.Student.UserId!.Value,
            SnapshotJson = "{}", PdfContent = [1], PdfSha256 = "hash" });
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        var request = new StudentStatusCorrectionRequest(StudentStatus.Active, fixture.Student.AdministrativeClassId,
            StudentStatus.Suspended, fixture.Student.AdministrativeClassId, "原始录入信息错误需要更正");
        Assert.IsType<ConflictObjectResult>(await controller.CorrectUnlinkedStudent(fixture.Student.Id, request, CancellationToken.None));
        Assert.Equal(StudentStatus.Active, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
    }
    [Fact]
    public async Task Grade_progress_does_not_reuse_a_previous_review_after_resubmission()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var submitted = DateTime.UtcNow.AddHours(-2);
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Submitted,
            SubmittedAt = submitted, ReviewedAt = submitted.AddHours(-1), ReviewComment = "旧意见" };
        var batch = new GradeSubmissionBatch { GradeSheetId = sheet.Id, SubmittedByUserId = Guid.NewGuid(),
            Status = GradeSheetStatus.Returned, SubmittedAt = submitted, ReviewedAt = submitted.AddHours(1), ReviewComment = "需要修改" };
        fixture.Db.AddRange(sheet, batch);
        await fixture.Db.SaveChangesAsync();
        var manager = new ApprovalsController(fixture.Db, new ManagerDataScope());
        var response = await manager.GetProgress("GradeSheet", sheet.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.True(progress.HistoryIncomplete);
        Assert.Equal("submitted", Assert.Single(progress.Steps).Kind);
        var batchResult = await manager.GetProgress("GradeSubmissionBatch", batch.Id, CancellationToken.None);
        var batchProgress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(batchResult.Result).Value);
        Assert.Equal(new[] { "submitted", "returned" }, batchProgress.Steps.Select(x => x.Kind));
        Assert.Equal("需要修改", batchProgress.Steps[1].Comment);
        foreach (var (type, id) in new[] { ("GradeSheet", sheet.Id), ("GradeSubmissionBatch", batch.Id) })
        {
            var file = Assert.IsType<FileContentResult>(await manager.DownloadApprovalForm(type, id, CancellationToken.None));
            using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false);
            Assert.Contains(fixture.CurrentCourse.Code, doc.MainDocumentPart!.Document!.Body!.InnerText);
            Assert.Contains("不包含成绩明细", doc.MainDocumentPart.Document.Body.InnerText);
        }
        Assert.IsType<NotFoundResult>(await fixture.Controller.DownloadApprovalForm("GradeSheet", sheet.Id, CancellationToken.None));
        Assert.IsType<NotFoundResult>((await fixture.Controller.GetProgress("GradeSheet", sheet.Id, CancellationToken.None)).Result);
        var otherCollege = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await otherCollege.GetProgress("GradeSubmissionBatch", batch.Id, CancellationToken.None)).Result);
        var counselorId = Guid.NewGuid();
        fixture.Db.Users.Add(new ApplicationUser { Id = counselorId, UserName = "grade-counselor", DisplayName = "辅导员" });
        var studentClass = await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId);
        studentClass!.CounselorUserId = counselorId;
        await fixture.Db.SaveChangesAsync();
        var counselor = new ApprovalsController(fixture.Db, new CounselorDataScope(counselorId));
        Assert.IsType<OkObjectResult>((await counselor.GetProgress("GradeSheet", sheet.Id, CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await counselor.GetProgress("GradeSubmissionBatch", batch.Id, CancellationToken.None)).Result);
        var otherCounselor = new ApprovalsController(fixture.Db, new CounselorDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await otherCounselor.GetProgress("GradeSheet", sheet.Id, CancellationToken.None)).Result);

        sheet.Status = GradeSheetStatus.Published;
        sheet.ReviewedAt = submitted.AddMinutes(30);
        sheet.PublishedAt = submitted.AddHours(1);
        sheet.ReviewComment = null;
        await fixture.Db.SaveChangesAsync();
        response = await manager.GetProgress("GradeSheet", sheet.Id, CancellationToken.None);
        progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.False(progress.HistoryIncomplete);
        Assert.Equal(new[] { "submitted", "approved", "published" }, progress.Steps.Select(x => x.Kind));
    }

    [Fact]
    public async Task Experiment_grade_progress_is_restricted_to_the_assigned_instructor()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var teacher = new Teacher { TeacherNumber = "EXP-TEACHER", Name = "实验教师", CollegeId = fixture.CurrentCourse.CollegeId, UserId = fixture.Student.UserId };
        var taskTeacher = new TeachingTaskTeacher { TeachingTaskId = fixture.CurrentTask.Id, TeacherId = teacher.Id };
        var project = new ExperimentProject { TeachingTaskId = fixture.CurrentTask.Id, Code = "EXP", Name = "实验", ArrangementMode = ExperimentArrangementMode.Centralized };
        var submitted = DateTime.UtcNow.AddHours(-2);
        var sheet = new ExperimentGradeSheet { ExperimentProjectId = project.Id, Status = ExperimentGradeSheetStatus.Returned,
            SubmittedAt = submitted, ReviewedAt = submitted.AddHours(1), ReviewComment = "请补材料" };
        var courseSheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Submitted, SubmittedAt = submitted };
        fixture.Db.AddRange(teacher, taskTeacher, project, sheet, courseSheet);
        await fixture.Db.SaveChangesAsync();
        var assigned = new ApprovalsController(fixture.Db, new TeacherDataScope(fixture.Student.UserId!.Value));
        var response = await assigned.GetProgress("ExperimentGradeSheet", sheet.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(new[] { "submitted", "returned" }, progress.Steps.Select(x => x.Kind));
        var file = Assert.IsType<FileContentResult>(await assigned.DownloadApprovalForm("ExperimentGradeSheet", sheet.Id, CancellationToken.None));
        using (var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false))
        {
            Assert.Contains("请补材料", doc.MainDocumentPart!.Document!.Body!.InnerText);
            Assert.Contains("EXP", doc.MainDocumentPart.Document.Body.InnerText);
        }
        Assert.IsType<OkObjectResult>((await assigned.GetProgress("GradeSheet", courseSheet.Id, CancellationToken.None)).Result);
        var outsider = new ApprovalsController(fixture.Db, new TeacherDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await outsider.GetProgress("ExperimentGradeSheet", sheet.Id, CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>(await outsider.DownloadApprovalForm("ExperimentGradeSheet", sheet.Id, CancellationToken.None));
        Assert.IsType<NotFoundResult>((await outsider.GetProgress("GradeSheet", courseSheet.Id, CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>((await fixture.Controller.GetProgress("ExperimentGradeSheet", sheet.Id, CancellationToken.None)).Result);

        var otherUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "non-instructor", DisplayName = "其他教师" };
        var otherTeacher = new Teacher { TeacherNumber = "NON-INSTRUCTOR", Name = "其他教师", CollegeId = fixture.CurrentCourse.CollegeId, UserId = otherUser.Id };
        var campus = new Campus { Code = "EXP-CAMP", Name = "校区" };
        var building = new Building { Code = "EXP-BLD", Name = "实验楼", CampusId = campus.Id };
        var classroom = new Classroom { Code = "EXP-R1", Name = "实验室", BuildingId = building.Id };
        var selfProject = new ExperimentProject { TeachingTaskId = fixture.CurrentTask.Id, Code = "SELF", Name = "自排实验", ArrangementMode = ExperimentArrangementMode.SelfScheduled };
        var session = new ExperimentSession { ExperimentProjectId = selfProject.Id, ClassroomId = classroom.Id };
        var instructor = new ExperimentSessionInstructor { ExperimentSessionId = session.Id, TeacherId = teacher.Id };
        var selfSheet = new ExperimentGradeSheet { ExperimentProjectId = selfProject.Id, Status = ExperimentGradeSheetStatus.Submitted, SubmittedAt = submitted };
        fixture.Db.AddRange(otherUser, otherTeacher, campus, building, classroom, selfProject, session, instructor, selfSheet,
            new TeachingTaskTeacher { TeachingTaskId = fixture.CurrentTask.Id, TeacherId = otherTeacher.Id });
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>((await assigned.GetProgress("ExperimentGradeSheet", selfSheet.Id, CancellationToken.None)).Result);
        var taskTeacherOnly = new ApprovalsController(fixture.Db, new TeacherDataScope(otherUser.Id));
        Assert.IsType<NotFoundResult>((await taskTeacherOnly.GetProgress("ExperimentGradeSheet", selfSheet.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Assessment_progress_shows_recorded_reviews_and_enforces_scope()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var userId = fixture.Student.UserId!.Value;
        var scheme = new ComprehensiveAssessmentScheme { Name = "方案", CreatedByUserId = userId };
        var dimension = new ComprehensiveAssessmentDimension { ComprehensiveAssessmentSchemeId = scheme.Id, Code = "D", Name = "维度" };
        var batch = new ComprehensiveAssessmentBatch { ComprehensiveAssessmentSchemeId = scheme.Id, Name = "批次", AcademicYear = "2026-2027", CreatedByUserId = userId };
        var submitted = DateTime.UtcNow.AddDays(-1);
        var declaration = new ComprehensiveAssessmentDeclaration
        {
            ComprehensiveAssessmentBatchId = batch.Id, ComprehensiveAssessmentDimensionId = dimension.Id,
            StudentId = fixture.Student.Id, Title = "材料", Category = "类别", Level = "等级",
            Status = ComprehensiveAssessmentDeclarationStatus.Rejected, SubmittedAt = submitted,
            CounselorReviewedAt = submitted.AddHours(1), CounselorComment = "初审通过",
            CollegeReviewedAt = submitted.AddHours(2), CollegeComment = "证据不足"
        };
        var appeal = new ComprehensiveAssessmentAppeal { ComprehensiveAssessmentBatchId = batch.Id, StudentId = fixture.Student.Id,
            Reason = "成绩异议", Status = ComprehensiveAssessmentAppealStatus.Approved, CreatedAt = submitted,
            ReviewedAt = submitted.AddHours(1), ReviewComment = "同意" };
        fixture.Db.AddRange(scheme, dimension, batch, declaration, appeal);
        await fixture.Db.SaveChangesAsync();
        var response = await fixture.Controller.GetProgress("AssessmentDeclaration", declaration.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(new[] { "submitted", "counselorApproved", "collegeRejected" }, progress.Steps.Select(x => x.Kind));
        Assert.Equal("证据不足", progress.Steps[2].Comment);
        var form = Assert.IsType<FileContentResult>(await fixture.Controller.DownloadApprovalForm("AssessmentDeclaration", declaration.Id, CancellationToken.None));
        using (var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(form.FileContents), false))
        {
            var text = word.MainDocumentPart!.Document!.Body!.InnerText;
            Assert.Contains("材料", text);
            Assert.Contains("初审通过", text);
            Assert.Contains("证据不足", text);
        }
        var appealResponse = await fixture.Controller.GetProgress("AssessmentAppeal", appeal.Id, CancellationToken.None);
        var appealProgress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(appealResponse.Result).Value);
        Assert.Equal(new[] { "submitted", "approved" }, appealProgress.Steps.Select(x => x.Kind));
        var outsider = new ApprovalsController(fixture.Db, new CounselorDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await outsider.GetProgress("AssessmentDeclaration", declaration.Id, CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>(await outsider.DownloadApprovalForm("AssessmentDeclaration", declaration.Id, CancellationToken.None));
        Assert.IsType<NotFoundResult>((await outsider.GetProgress("AssessmentAppeal", appeal.Id, CancellationToken.None)).Result);
        declaration.Status = ComprehensiveAssessmentDeclarationStatus.Withdrawn;
        declaration.CounselorReviewedAt = null;
        declaration.CollegeReviewedAt = null;
        await fixture.Db.SaveChangesAsync();
        response = await fixture.Controller.GetProgress("AssessmentDeclaration", declaration.Id, CancellationToken.None);
        progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.True(progress.HistoryIncomplete);
        Assert.Equal("submitted", Assert.Single(progress.Steps).Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StudentAffairsAdmin_SeesAssessmentWorkAcrossColleges(bool alsoCollegeAdmin)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var scheme = new ComprehensiveAssessmentScheme { Name = "方案", CreatedByUserId = fixture.Student.UserId!.Value };
        var dimension = new ComprehensiveAssessmentDimension { ComprehensiveAssessmentSchemeId = scheme.Id, Code = "D", Name = "维度" };
        var batch = new ComprehensiveAssessmentBatch { ComprehensiveAssessmentSchemeId = scheme.Id, Name = "批次", AcademicYear = "2026-2027", CreatedByUserId = fixture.Student.UserId.Value };
        var declaration = new ComprehensiveAssessmentDeclaration { ComprehensiveAssessmentBatchId = batch.Id, ComprehensiveAssessmentDimensionId = dimension.Id,
            StudentId = fixture.Student.Id, Title = "材料", Category = "类别", Level = "等级", Status = ComprehensiveAssessmentDeclarationStatus.CounselorApproved, SubmittedAt = DateTime.UtcNow };
        var appeal = new ComprehensiveAssessmentAppeal { ComprehensiveAssessmentBatchId = batch.Id, StudentId = fixture.Student.Id,
            Reason = "成绩异议", Status = ComprehensiveAssessmentAppealStatus.Submitted };
        fixture.Db.AddRange(scheme, dimension, batch, declaration, appeal);
        await fixture.Db.SaveChangesAsync();
        var roles = alsoCollegeAdmin ? new[] { SystemRoles.StudentAffairsAdmin, SystemRoles.CollegeAdmin } : [SystemRoles.StudentAffairsAdmin];
        var controller = new ApprovalsController(fixture.Db, new SpecialistDataScope(Guid.NewGuid(), Guid.NewGuid(), roles));
        var pending = await controller.GetPending(1, 20, CancellationToken.None);
        var result = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(pending.Result).Value);
        Assert.Single(result.Items, x => x.Id == declaration.Id);
        Assert.Single(result.Items, x => x.Id == appeal.Id);
        Assert.IsType<OkObjectResult>((await controller.GetProgress("AssessmentDeclaration", declaration.Id, CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await controller.GetProgress("AssessmentAppeal", appeal.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Classroom_progress_preserves_approval_and_later_cancellation_with_role_scope()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var campus = new Campus { Code = "CAMP", Name = "校区" };
        var building = new Building { Code = "BLD", Name = "教学楼", CampusId = campus.Id };
        var room = new Classroom { Code = "R1", Name = "教室", BuildingId = building.Id };
        var created = DateTime.UtcNow.AddHours(-3);
        var reservation = new ClassroomReservation
        {
            ApplicantUserId = fixture.Student.UserId!.Value, ApplicantName = fixture.Student.Name,
            ApplicantCollegeId = fixture.CurrentCourse.CollegeId, AcademicTermId = fixture.CurrentTerm.Id,
            ClassroomId = room.Id, Purpose = "活动", ContactPhone = "123456", Status = ClassroomReservationStatus.Cancelled,
            CreatedAt = created, ReviewedAt = created.AddHours(1), CancelledAt = created.AddHours(2), ReviewComment = "同意"
        };
        fixture.Db.AddRange(campus, building, room, reservation);
        await fixture.Db.SaveChangesAsync();
        var own = await fixture.Controller.GetProgress("ClassroomReservation", reservation.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(own.Result).Value);
        Assert.Equal(new[] { "submitted", "approved", "cancelled" }, progress.Steps.Select(x => x.Kind));
        Assert.False(progress.HistoryIncomplete);
        var otherCollege = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await otherCollege.GetProgress("ClassroomReservation", reservation.Id, CancellationToken.None)).Result);
        var superOnly = new ApprovalsController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NotFoundResult>((await superOnly.GetProgress("ClassroomReservation", reservation.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Dormitory_progress_uses_recorded_stage_decisions_and_scoped_access()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var submitted = DateTime.UtcNow.AddDays(-1);
        var application = new DormitoryApplication
        {
            StudentId = fixture.Student.Id, Reason = "住宿申请", Status = DormitoryApplicationStatus.Rejected,
            SubmittedAt = submitted, CounselorReviewedAt = submitted.AddHours(1), CounselorComment = "初审同意",
            FinalReviewedAt = submitted.AddHours(2), FinalComment = "床位不足"
        };
        fixture.Db.DormitoryApplications.Add(application);
        await fixture.Db.SaveChangesAsync();
        var response = await fixture.Controller.GetProgress("DormitoryApplication", application.Id, CancellationToken.None);
        var result = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(new[] { "submitted", "counselorApproved", "dormitoryRejected" }, result.Steps.Select(x => x.Kind));
        Assert.Equal("床位不足", result.Steps[2].Comment);
        var outsider = new ApprovalsController(fixture.Db, new CounselorDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await outsider.GetProgress("DormitoryApplication", application.Id, CancellationToken.None)).Result);
        var dualRole = new ApprovalsController(fixture.Db, new DualRoleDataScope(fixture.Student.UserId!.Value));
        Assert.IsType<OkObjectResult>((await dualRole.GetProgress("DormitoryApplication", application.Id, CancellationToken.None)).Result);
        application.Status = DormitoryApplicationStatus.Cancelled;
        application.CounselorReviewedAt = null;
        application.FinalReviewedAt = null;
        await fixture.Db.SaveChangesAsync();
        var cancelled = await fixture.Controller.GetProgress("DormitoryApplication", application.Id, CancellationToken.None);
        var cancelledProgress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(cancelled.Result).Value);
        Assert.True(cancelledProgress.HistoryIncomplete);
        Assert.Equal("submitted", Assert.Single(cancelledProgress.Steps).Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DormitoryAdmin_SeesFinalReviewAcrossCollegesAndProgress(bool alsoCollegeAdmin)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var application = new DormitoryApplication
        {
            StudentId = fixture.Student.Id, Reason = "住宿申请", Status = DormitoryApplicationStatus.CounselorApproved,
            SubmittedAt = DateTime.UtcNow.AddHours(-1), CounselorReviewedAt = DateTime.UtcNow
        };
        fixture.Db.DormitoryApplications.Add(application);
        await fixture.Db.SaveChangesAsync();
        var roles = alsoCollegeAdmin ? new[] { SystemRoles.DormitoryAdmin, SystemRoles.CollegeAdmin } : [SystemRoles.DormitoryAdmin];
        var controller = new ApprovalsController(fixture.Db, new SpecialistDataScope(Guid.NewGuid(), Guid.NewGuid(), roles));
        var pending = await controller.GetPending(1, 20, CancellationToken.None, type: "DormitoryApplication");
        var result = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(pending.Result).Value);
        Assert.Contains(result.Items, x => x.Id == application.Id && x.Stage == "dormitory");
        Assert.IsType<OkObjectResult>((await controller.GetProgress("DormitoryApplication", application.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Teacher_course_progress_is_visible_only_to_owner_or_scoped_manager()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var teacher = new Teacher { TeacherNumber = "T-HISTORY", Name = "教师", CollegeId = fixture.CurrentCourse.CollegeId, UserId = fixture.Student.UserId };
        var application = new TeacherCourseApplication
        {
            TeacherId = teacher.Id, CourseId = fixture.CurrentCourse.Id, AcademicTermId = fixture.CurrentTerm.Id,
            Status = TeacherCourseApplicationStatus.Rejected, ReviewedAt = DateTime.UtcNow, ReviewComment = "不符合条件"
        };
        fixture.Db.AddRange(teacher, application);
        await fixture.Db.SaveChangesAsync();
        var response = await fixture.Controller.GetProgress("TeacherCourseApplication", application.Id, CancellationToken.None);
        var result = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(new[] { "started", "rejected" }, result.Steps.Select(x => x.Kind));
        var file = Assert.IsType<FileContentResult>(await fixture.Controller.DownloadApprovalForm("TeacherCourseApplication", application.Id, CancellationToken.None));
        using (var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false))
        {
            var text = word.MainDocumentPart!.Document!.Body!.InnerText;
            Assert.Contains("T-HISTORY", text);
            Assert.Contains("不符合条件", text);
            Assert.Contains("仅展示当前一轮", text);
        }
        var otherCollege = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await otherCollege.GetProgress("TeacherCourseApplication", application.Id, CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>(await otherCollege.DownloadApprovalForm("TeacherCourseApplication", application.Id, CancellationToken.None));
        var sameCollege = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        Assert.IsType<OkObjectResult>((await sameCollege.GetProgress("TeacherCourseApplication", application.Id, CancellationToken.None)).Result);
        var dualRole = new ApprovalsController(fixture.Db, new DualRoleDataScope(fixture.Student.UserId!.Value));
        Assert.IsType<OkObjectResult>((await dualRole.GetProgress("TeacherCourseApplication", application.Id, CancellationToken.None)).Result);
        application.Status = TeacherCourseApplicationStatus.Withdrawn;
        application.ReviewedAt = null;
        await fixture.Db.SaveChangesAsync();
        var withdrawn = await fixture.Controller.GetProgress("TeacherCourseApplication", application.Id, CancellationToken.None);
        var withdrawnProgress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(withdrawn.Result).Value);
        Assert.True(withdrawnProgress.HistoryIncomplete);
        Assert.Equal("started", Assert.Single(withdrawnProgress.Steps).Kind);
    }

    [Fact]
    public async Task Adjustment_draft_does_not_claim_it_was_submitted()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var draft = new CourseAdjustment { TeachingTaskId = fixture.CurrentTask.Id, ApplicantUserId = fixture.Student.UserId!.Value, Status = CourseAdjustmentStatus.Draft,
            Type = CourseAdjustmentType.Reschedule, SourceDate = new DateOnly(2026, 11, 20), SourceWeek = 12,
            SourceStartPeriod = 1, SourcePeriodCount = 2, TargetDate = new DateOnly(2026, 11, 23), StartPeriod = 3, PeriodCount = 2, Reason = "申请调课" };
        fixture.Db.CourseAdjustments.Add(draft);
        await fixture.Db.SaveChangesAsync();
        var response = await fixture.Controller.GetProgress("CourseAdjustment", draft.Id, CancellationToken.None);
        var result = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal("created", Assert.Single(result.Steps).Kind);
        Assert.False(result.HistoryIncomplete);
        var file = Assert.IsType<FileContentResult>(await fixture.Controller.DownloadApprovalForm("CourseAdjustment", draft.Id, CancellationToken.None));
        using (var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false))
        {
            var text = word.MainDocumentPart!.Document!.Body!.InnerText;
            Assert.Contains("2026-11-20", text);
            Assert.Contains("2026-11-23", text);
            Assert.Contains("未提交", text);
            Assert.Contains("申请调课", text);
        }
        var outsider = new ApprovalsController(fixture.Db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.DownloadApprovalForm("CourseAdjustment", draft.Id, CancellationToken.None));
        var dualRole = new ApprovalsController(fixture.Db, new DualRoleDataScope(fixture.Student.UserId!.Value));
        Assert.IsType<OkObjectResult>((await dualRole.GetProgress("CourseAdjustment", draft.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public void Overdue_filter_translates_with_mysql_provider()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=design;User=design;Password=unused")
            .Options;
        using var db = new AppDbContext(options);
        var target = db.GradeSubmissionBatches.WhereApprovalId(x => x.Id, Guid.NewGuid())
            .WhereApprovalId(x => x.GradeSheetId, Guid.NewGuid()).Select(x => x.Id).ToQueryString();
        Assert.Contains("GradeSheetId", target);
        var sql = db.GradeSheets.WhereApprovalBefore(x => x.SubmittedAt ?? x.CreatedAt, DateTime.UtcNow).ToQueryString();
        Assert.Contains("COALESCE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Overdue_filter_applies_before_counts_and_pagination()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        fixture.Db.AddRange(
            new CourseExemption { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "已等待", SubmittedAt = DateTime.UtcNow.AddHours(-100) },
            new DeferredExam { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "刚提交", SubmittedAt = DateTime.UtcNow.AddHours(-4) },
            new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Submitted, SubmittedAt = null, CreatedAt = DateTime.UtcNow.AddHours(-80) });
        await fixture.Db.SaveChangesAsync();
        var controller = new ApprovalsController(fixture.Db, new ManagerDataScope());
        var response = await controller.GetPending(1, 1, CancellationToken.None, oldestFirst: true, overdueHours: 72);
        var result = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(2, result.Total);
        Assert.Equal("CourseExemption", Assert.Single(result.Items).Type);
        Assert.Equal(1, result.Counts["CourseExemption"]);
        Assert.Equal(1, result.Counts["GradeSheet"]);
        Assert.False(result.Counts.ContainsKey("DeferredExam"));
        var invalid = await controller.GetPending(1, 20, CancellationToken.None, overdueHours: 0);
        Assert.IsType<ObjectResult>(invalid.Result);
    }

    [Fact]
    public async Task Student_status_cancellation_is_recorded_in_progress()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "撤回申请", State = StudentStatusChangeState.Submitted };
        fixture.Db.StudentStatusChanges.Add(change);
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        Assert.IsType<NoContentResult>(await controller.Cancel(change.Id, CancellationToken.None));
        var response = await fixture.Controller.GetProgress("StudentStatusChange", change.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.False(progress.HistoryIncomplete);
        Assert.Equal(new[] { "submitted", "cancelled" }, progress.Steps.Select(x => x.Kind));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Student_status_cancel_denies_other_accounts_and_reviewed_applications(bool otherAccount)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var state = otherAccount ? StudentStatusChangeState.Submitted : StudentStatusChangeState.CounselorApproved;
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "撤回权限", State = state };
        fixture.Db.StudentStatusChanges.Add(change);
        await fixture.Db.SaveChangesAsync();
        var actor = otherAccount ? Guid.NewGuid() : fixture.Student.UserId!.Value;
        var controller = new StudentStatusChangesController(fixture.Db, new StudentDataScope(actor));

        var result = await controller.Cancel(change.Id, CancellationToken.None);

        if (otherAccount) Assert.IsType<NotFoundResult>(result);
        else Assert.IsType<ConflictObjectResult>(result);
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(state, (await fixture.Db.StudentStatusChanges.FindAsync(change.Id))!.State);
        Assert.False(await fixture.Db.StudentStatusChangeEvents.AnyAsync(x => x.StudentStatusChangeId == change.Id));
    }

    [Fact]
    public async Task Student_status_concurrent_review_does_not_persist_a_stale_event()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "并发测试", State = StudentStatusChangeState.Submitted };
        fixture.Db.StudentStatusChanges.Add(change);
        await fixture.Db.SaveChangesAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(fixture.Db.Database.GetDbConnection()).Options;
        await using var other = new AppDbContext(options);
        var stale = await other.StudentStatusChanges.SingleAsync(x => x.Id == change.Id);
        change.State = StudentStatusChangeState.CounselorApproved;
        await fixture.Db.SaveChangesAsync();
        stale.State = StudentStatusChangeState.Rejected;
        other.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent
        {
            StudentStatusChangeId = change.Id, FromState = StudentStatusChangeState.Submitted,
            ToState = StudentStatusChangeState.Rejected, ActorUserId = Guid.NewGuid(), OccurredAt = DateTime.UtcNow
        });
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync());
        Assert.Equal(0, await fixture.Db.StudentStatusChangeEvents.CountAsync());
    }

    [Fact]
    public async Task Sqlite_student_status_history_upgrade_is_repeatable()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        await fixture.Db.Database.ExecuteSqlRawAsync("DROP TABLE StudentStatusChangeEvents");
        var migrator = new DevelopmentSqliteMigrator(fixture.Db, NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();
        await migrator.MigrateAsync();
        Assert.Equal(0, await fixture.Db.StudentStatusChangeEvents.CountAsync());
        Assert.NotNull(await fixture.Db.Students.FindAsync(fixture.Student.Id));
    }

    [Fact]
    public async Task Student_status_progress_records_each_review_atomically()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var counselorId = Guid.NewGuid();
        fixture.Db.Users.Add(new ApplicationUser { Id = counselorId, UserName = "history-counselor", DisplayName = "辅导员" });
        var studentClass = await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId);
        studentClass!.CounselorUserId = counselorId;
        var change = new StudentStatusChange
        {
            StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended,
            Reason = "需要休学", State = StudentStatusChangeState.Submitted,
            AffectedTermId = fixture.CurrentTerm.Id
        };
        fixture.Db.StudentStatusChanges.Add(change);
        await fixture.Db.SaveChangesAsync();

        var counselor = new StudentStatusChangesController(fixture.Db, new CounselorDataScope(counselorId));
        var college = new StudentStatusChangesController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var academic = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await counselor.Review(change.Id, new StudentStatusReviewRequest(true, "辅导员意见"), CancellationToken.None));
        Assert.IsType<NoContentResult>(await college.Review(change.Id, new StudentStatusReviewRequest(true, "学院意见"), CancellationToken.None));
        Assert.IsType<NoContentResult>(await academic.Review(change.Id, new StudentStatusReviewRequest(true, "校级意见"), CancellationToken.None));
        Assert.Equal(StudentStatus.Suspended, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
        var response = await fixture.Controller.GetProgress("StudentStatusChange", change.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.False(progress.HistoryIncomplete);
        Assert.Equal(new[] { "submitted", "counselorApproved", "collegeApproved", "finalApproved" }, progress.Steps.Select(x => x.Kind));
        Assert.Equal(new[] { "辅导员意见", "学院意见", "校级意见" }, progress.Steps.Skip(1).Select(x => x.Comment));
        Assert.Equal(3, await fixture.Db.StudentStatusChangeEvents.CountAsync());
        Assert.False(await fixture.Db.ApprovalReviewEvents.AnyAsync(x => x.ApprovalId == change.Id));
        var outsider = new ApprovalsController(fixture.Db, new CounselorDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await outsider.GetProgress("StudentStatusChange", change.Id, CancellationToken.None)).Result);
        var dualRole = new ApprovalsController(fixture.Db, new DualRoleDataScope(fixture.Student.UserId!.Value));
        Assert.IsType<OkObjectResult>((await dualRole.GetProgress("StudentStatusChange", change.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Suspension_withdraws_unfinished_enrollment_and_excludes_class_roster_after_resumption()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var round = new CourseSelectionRound { AcademicTermId = fixture.CurrentTerm.Id, Name = "选课" };
        var offering = new CourseSelectionOffering { CourseSelectionRoundId = round.Id, TeachingTaskId = fixture.CurrentTask.Id, Capacity = 20 };
        var enrollment = new CourseEnrollment { CourseSelectionOfferingId = offering.Id, StudentId = fixture.Student.Id };
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "因病申请休学",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id };
        fixture.Db.AddRange(round, offering, enrollment, change);
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(CourseEnrollmentStatus.Withdrawn, (await fixture.Db.CourseEnrollments.FindAsync(enrollment.Id))!.Status);
        Assert.Single(await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync());
        var student = await fixture.Db.Students.FindAsync(fixture.Student.Id);
        student!.Status = StudentStatus.Active;
        await fixture.Db.SaveChangesAsync();
        Assert.Empty(await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.ForTask(fixture.Db, fixture.CurrentTask.Id).ToListAsync());
    }

    [Fact]
    public async Task Suspension_cancels_future_lab_bookings_and_preserves_today_and_other_students()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var campus = new Campus { Code = "LAB-C", Name = "校区" };
        var building = new Building { Code = "LAB-B", Name = "实验楼", CampusId = campus.Id };
        var room = new Classroom { Code = "LAB-R", Name = "实验室", BuildingId = building.Id, Capacity = 20 };
        var project = new ExperimentProject { Code = "LAB-P", Name = "实验项目", TeachingTaskId = fixture.CurrentTask.Id,
            ArrangementMode = ExperimentArrangementMode.SelfScheduled, StartDate = today, EndDate = today.AddDays(2), Status = ExperimentProjectStatus.Published };
        var completedTask = new TeachingTask { TaskNumber = "LAB-COMPLETED", Name = "已完成课程", CourseId = fixture.SubstituteCourse.Id,
            AcademicTermId = fixture.CurrentTerm.Id, Capacity = 20, Status = TeachingTaskStatus.Published,
            Classes = [new TeachingTaskClass { AdministrativeClassId = fixture.Student.AdministrativeClassId }] };
        var completedGrade = new GradeRecord { StudentId = fixture.Student.Id, TotalScore = 85, IsPassed = true, PublishedAt = DateTime.UtcNow.AddDays(-1) };
        var completedSheet = new GradeSheet { TeachingTaskId = completedTask.Id, Status = GradeSheetStatus.Published, Records = [completedGrade] };
        var completedProject = new ExperimentProject { Code = "LAB-COMPLETED", Name = "已完成课程预约", TeachingTaskId = completedTask.Id,
            ArrangementMode = ExperimentArrangementMode.SelfScheduled, StartDate = today, EndDate = today.AddDays(2), Status = ExperimentProjectStatus.Published };
        var completedSession = new ExperimentSession { ExperimentProjectId = completedProject.Id, ClassroomId = room.Id,
            SessionDate = today.AddDays(1), StartPeriod = 3, PeriodCount = 2, Capacity = 20, ReservedCount = 1 };
        var completedBooking = new ExperimentBooking { StudentId = fixture.Student.Id, ExperimentProjectId = completedProject.Id,
            ExperimentSessionId = completedSession.Id };
        var todayProject = new ExperimentProject { Code = "LAB-TODAY", Name = "当日实验", TeachingTaskId = fixture.CurrentTask.Id,
            ArrangementMode = ExperimentArrangementMode.SelfScheduled, StartDate = today, EndDate = today, Status = ExperimentProjectStatus.Published };
        var pastProject = new ExperimentProject { Code = "LAB-PAST", Name = "历史实验", TeachingTaskId = fixture.CurrentTask.Id,
            ArrangementMode = ExperimentArrangementMode.SelfScheduled, StartDate = today.AddDays(-1), EndDate = today.AddDays(-1), Status = ExperimentProjectStatus.Published };
        var future = new ExperimentSession { ExperimentProjectId = project.Id, ClassroomId = room.Id, SessionDate = today.AddDays(1),
            StartPeriod = 1, PeriodCount = 2, Capacity = 20, ReservedCount = 2 };
        var current = new ExperimentSession { ExperimentProjectId = todayProject.Id, ClassroomId = room.Id, SessionDate = today,
            StartPeriod = 1, PeriodCount = 2, Capacity = 20, ReservedCount = 1 };
        var past = new ExperimentSession { ExperimentProjectId = pastProject.Id, ClassroomId = room.Id, SessionDate = today.AddDays(-1),
            StartPeriod = 1, PeriodCount = 2, Capacity = 20, ReservedCount = 1 };
        var other = new Student { StudentNumber = "OTHER-LAB", Name = "另一学生", AdministrativeClassId = fixture.Student.AdministrativeClassId,
            EnrollmentYear = 2026, EnrollmentDate = fixture.Student.EnrollmentDate };
        var futureBooking = new ExperimentBooking { StudentId = fixture.Student.Id, ExperimentProjectId = project.Id, ExperimentSessionId = future.Id };
        var todayBooking = new ExperimentBooking { StudentId = fixture.Student.Id, ExperimentProjectId = todayProject.Id, ExperimentSessionId = current.Id };
        var pastBooking = new ExperimentBooking { StudentId = fixture.Student.Id, ExperimentProjectId = pastProject.Id, ExperimentSessionId = past.Id };
        var otherBooking = new ExperimentBooking { StudentId = other.Id, ExperimentProjectId = project.Id, ExperimentSessionId = future.Id };
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "申请休学",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id };
        fixture.Db.AddRange(campus, building, room, project, todayProject, pastProject, future, current, past, other, futureBooking, todayBooking, pastBooking,
            otherBooking, completedTask, completedSheet, completedProject, completedSession, completedBooking, change);
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        var impact = Assert.IsType<OkObjectResult>(await controller.GetCourseImpact(change.Id, CancellationToken.None));
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(impact.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        var courseImpact = json.RootElement.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("teachingTaskId").GetGuid() == fixture.CurrentTask.Id);
        Assert.Equal(1, courseImpact.GetProperty("futureExperimentBookings").GetInt32());
        Assert.IsType<NoContentResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(ExperimentBookingStatus.Cancelled, (await fixture.Db.ExperimentBookings.FindAsync(futureBooking.Id))!.Status);
        Assert.Equal(ExperimentBookingStatus.Booked, (await fixture.Db.ExperimentBookings.FindAsync(todayBooking.Id))!.Status);
        Assert.Equal(ExperimentBookingStatus.Booked, (await fixture.Db.ExperimentBookings.FindAsync(otherBooking.Id))!.Status);
        Assert.Equal(1, (await fixture.Db.ExperimentSessions.FindAsync(future.Id))!.ReservedCount);
        Assert.Equal(ExperimentBookingStatus.Cancelled, (await fixture.Db.ExperimentBookings.FindAsync(completedBooking.Id))!.Status);
        Assert.Equal(0, (await fixture.Db.ExperimentSessions.FindAsync(completedSession.Id))!.ReservedCount);
        Assert.Equal(85, (await fixture.Db.GradeRecords.FindAsync(completedGrade.Id))!.TotalScore);
        var effects = await fixture.Db.StudentStatusChangeExperimentEffects.OrderBy(x => x.ExperimentBookingId).ToListAsync();
        Assert.Equal(2, effects.Count);
        Assert.Contains(effects, effect => effect.ExperimentBookingId == futureBooking.Id && effect.ExperimentSessionId == future.Id);
        Assert.Contains(effects, effect => effect.ExperimentBookingId == completedBooking.Id && effect.ExperimentSessionId == completedSession.Id);
        Assert.IsType<OkObjectResult>(await controller.GetExperimentEffects(change.Id, CancellationToken.None));
        var followUp = Assert.IsType<OkObjectResult>(await controller.GetExperimentFollowUp(change.Id, CancellationToken.None));
        using var followUpJson = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(followUp.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Assert.Equal(todayBooking.Id, Assert.Single(followUpJson.RootElement.EnumerateArray()).GetProperty("bookingId").GetGuid());
        var outsider = new StudentStatusChangesController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.CancelFollowUpExperiment(change.Id, todayBooking.Id,
            new StudentExperimentCancellationRequest("经核实当日实验尚未开始"), CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await controller.CancelFollowUpExperiment(change.Id, pastBooking.Id,
            new StudentExperimentCancellationRequest("经核实当日实验尚未开始"), CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.CancelFollowUpExperiment(change.Id, todayBooking.Id,
            new StudentExperimentCancellationRequest("经核实当日实验尚未开始"), CancellationToken.None));
        Assert.Equal(ExperimentBookingStatus.Booked, (await fixture.Db.ExperimentBookings.FindAsync(pastBooking.Id))!.Status);
        Assert.Equal(ExperimentBookingStatus.Cancelled, (await fixture.Db.ExperimentBookings.FindAsync(todayBooking.Id))!.Status);
        Assert.Equal(0, (await fixture.Db.ExperimentSessions.FindAsync(current.Id))!.ReservedCount);
        Assert.Equal("经核实当日实验尚未开始", (await fixture.Db.StudentStatusChangeExperimentEffects.SingleAsync(x => x.ExperimentBookingId == todayBooking.Id)).Reason);
    }

    [Fact]
    public async Task Curriculum_does_not_report_an_excluded_class_as_in_progress_or_failed()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var classRecord = await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId);
        var plan = new CurriculumPlan { MajorId = classRecord!.MajorId, Name = "方案", Version = "1", EffectiveGrade = classRecord.Grade,
            Status = CurriculumPlanStatus.Published, Modules = [new CurriculumModule { Code = "M", Name = "模块",
                Courses = [new CurriculumCourse { CourseId = fixture.CurrentCourse.Id, RecommendedSemester = 1, Type = CurriculumCourseType.Required }] }] };
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "休学", State = StudentStatusChangeState.Approved };
        fixture.Db.AddRange(plan, change, new StudentStatusChangeCourseEffect { StudentStatusChangeId = change.Id,
            StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id });
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentCurriculumController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var response = Assert.IsType<OkObjectResult>(await controller.GetMine(CancellationToken.None));
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(response.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        var summary = json.RootElement.GetProperty("plan").GetProperty("summary");
        Assert.Equal(0, summary.GetProperty("inProgressCourseCount").GetInt32());
        Assert.Equal(0, summary.GetProperty("failedCourseCount").GetInt32());
        var course = json.RootElement.GetProperty("plan").GetProperty("modules")[0].GetProperty("courses")[0];
        Assert.True(course.GetProperty("isCatchUp").GetBoolean());
        fixture.Db.GradeSheets.Add(new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Published,
            Records = [new GradeRecord { StudentId = fixture.Student.Id, TotalScore = 55, IsPassed = false, PublishedAt = DateTime.UtcNow }] });
        await fixture.Db.SaveChangesAsync();
        var failedResponse = Assert.IsType<OkObjectResult>(await controller.GetMine(CancellationToken.None));
        using var failedJson = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(failedResponse.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        var failedCourse = failedJson.RootElement.GetProperty("plan").GetProperty("modules")[0].GetProperty("courses")[0];
        Assert.False(failedCourse.GetProperty("isCatchUp").GetBoolean());
        Assert.True(failedCourse.GetProperty("hasFailedAttempt").GetBoolean());
    }

    [Fact]
    public async Task Suspension_is_blocked_when_an_unpublished_grade_needs_review()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "因病申请休学",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id };
        fixture.Db.AddRange(change, new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id,
            Records = [new GradeRecord { StudentId = fixture.Student.Id, RegularScore = 40 }] });
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<ConflictObjectResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(StudentStatus.Active, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
        Assert.Empty(await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync());
    }

    [Fact]
    public async Task Suspension_requires_explicit_confirmation_and_archives_editable_draft_grade()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "因病申请休学",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id };
        var item = new GradeItem { Name = "实验", Weight = 100 };
        var row = new GradeRecord { StudentId = fixture.Student.Id, RegularScore = 40, Notes = "尚未完成",
            ItemScores = [new GradeItemScore { GradeItemId = item.Id, Score = 35 }] };
        fixture.Db.AddRange(change, new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Items = [item], Records = [row] });
        await fixture.Db.SaveChangesAsync();
        var manager = new ManagerDataScope();
        var controller = new StudentStatusChangesController(fixture.Db, manager);
        var impactResponse = Assert.IsType<OkObjectResult>(await controller.GetCourseImpact(change.Id, CancellationToken.None));
        using var impactJson = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(impactResponse.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Assert.Equal("ArchiveDraftGrade", impactJson.RootElement.GetProperty("items")[0].GetProperty("disposition").GetString());
        Assert.Equal(40, impactJson.RootElement.GetProperty("items")[0].GetProperty("grade").GetProperty("regularScore").GetDecimal());
        Assert.IsType<ConflictObjectResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.NotNull(await fixture.Db.GradeRecords.FindAsync(row.Id));
        Assert.IsType<NoContentResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null, true), CancellationToken.None));
        Assert.Null(await fixture.Db.GradeRecords.FindAsync(row.Id));
        var archive = await fixture.Db.StudentStatusChangeGradeArchives.SingleAsync();
        Assert.Equal(row.Id, archive.OriginalGradeRecordId);
        Assert.Equal(manager.Current.UserId, archive.ArchivedByUserId);
        using var snapshot = System.Text.Json.JsonDocument.Parse(archive.SnapshotJson);
        Assert.Equal(40, snapshot.RootElement.GetProperty("regularScore").GetDecimal());
        Assert.Equal(35, snapshot.RootElement.GetProperty("items")[0].GetProperty("score").GetDecimal());
        Assert.Equal(100, snapshot.RootElement.GetProperty("items")[0].GetProperty("weight").GetDecimal());
        Assert.Equal("Percentage", snapshot.RootElement.GetProperty("sheet").GetProperty("evaluationMethod").GetString());
        Assert.Single(await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync());
    }

    [Fact]
    public async Task Suspension_never_auto_archives_a_submitted_grade_even_with_confirmation()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "因病申请休学",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id };
        var row = new GradeRecord { StudentId = fixture.Student.Id, RegularScore = 40 };
        fixture.Db.AddRange(change, new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id,
            Status = GradeSheetStatus.Submitted, Records = [row] });
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<ConflictObjectResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null, true), CancellationToken.None));
        Assert.NotNull(await fixture.Db.GradeRecords.FindAsync(row.Id));
        Assert.Empty(await fixture.Db.StudentStatusChangeGradeArchives.ToListAsync());
    }

    [Fact]
    public async Task Suspension_removes_only_empty_draft_grade_rows_and_keeps_an_audit_effect()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "因病申请休学",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id };
        var item = new GradeItem { Name = "平时成绩", Weight = 100 };
        var row = new GradeRecord { StudentId = fixture.Student.Id, ItemScores = [new GradeItemScore { GradeItemId = item.Id }] };
        fixture.Db.AddRange(change, new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Items = [item], Records = [row] });
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Null(await fixture.Db.GradeRecords.FindAsync(row.Id));
        Assert.Equal(fixture.CurrentTask.Id, (await fixture.Db.StudentStatusChangeCourseEffects.SingleAsync()).TeachingTaskId);
    }

    [Fact]
    public async Task Suspension_preserves_an_official_completed_grade()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "因病申请休学",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id };
        var record = new GradeRecord { StudentId = fixture.Student.Id, TotalScore = 80, IsPassed = true, PublishedAt = DateTime.UtcNow };
        fixture.Db.AddRange(change, new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id,
            Status = GradeSheetStatus.Published, Records = [record] });
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(80, (await fixture.Db.GradeRecords.FindAsync(record.Id))!.TotalScore);
        Assert.Empty(await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync());
    }

    [Fact]
    public async Task Enlistment_retains_status_and_resumption_assigns_approved_class()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var targetClass = new AdministrativeClass { Code = "CS2027-01", Name = "计科 2027-1 班",
            MajorId = (await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId))!.MajorId, Grade = 2027 };
        var enlistment = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Enlistment,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Retained, Reason = "应征入伍保留学籍",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id,
            OriginalClassId = fixture.Student.AdministrativeClassId };
        fixture.Db.AddRange(targetClass, enlistment);
        await fixture.Db.SaveChangesAsync();
        var manager = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await manager.Review(enlistment.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(StudentStatus.Retained, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
        var resumption = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Resumption,
            OriginalStatus = StudentStatus.Retained, TargetStatus = StudentStatus.Active, Reason = "退役后申请复学",
            State = StudentStatusChangeState.CollegeApproved, OriginalClassId = fixture.Student.AdministrativeClassId, TargetClassId = targetClass.Id,
            AffectedTermId = fixture.CurrentTerm.Id };
        fixture.Db.Add(resumption);
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await manager.Review(resumption.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        var student = await fixture.Db.Students.FindAsync(fixture.Student.Id);
        Assert.Equal(StudentStatus.Active, student!.Status);
        Assert.Equal(targetClass.Id, student.AdministrativeClassId);
        Assert.Equal(2026, student.EnrollmentYear);
    }

    [Fact]
    public async Task Resumption_rejects_a_target_class_in_another_major()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        fixture.Student.Status = StudentStatus.Suspended;
        var otherMajor = new Major { Code = "OTHER", Name = "其他专业", CollegeId = fixture.CurrentCourse.CollegeId, DegreeType = "工学" };
        var otherClass = new AdministrativeClass { Code = "OTHER27", Name = "其他班", MajorId = otherMajor.Id, Grade = 2027 };
        fixture.Db.AddRange(otherMajor, otherClass);
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var result = await controller.Create(new StudentStatusChangeRequest(StudentStatusChangeType.Resumption,
            "休学期满申请办理复学", fixture.CurrentTerm.Id, TargetClassId: otherClass.Id), CancellationToken.None);
        Assert.IsAssignableFrom<ProblemDetails>(Assert.IsType<ObjectResult>(result).Value);
        Assert.Empty(await fixture.Db.StudentStatusChanges.ToListAsync());
    }

    [Fact]
    public async Task Enlistment_application_requires_a_service_date()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var invalid = await controller.Create(new StudentStatusChangeRequest(StudentStatusChangeType.Enlistment,
            "应征入伍申请保留学籍", fixture.CurrentTerm.Id), CancellationToken.None);
        Assert.IsAssignableFrom<ProblemDetails>(Assert.IsType<ObjectResult>(invalid).Value);
        var beforeEnrollment = await controller.Create(new StudentStatusChangeRequest(StudentStatusChangeType.Enlistment,
            "应征入伍申请保留学籍", fixture.CurrentTerm.Id, ServiceStartDate: fixture.Student.EnrollmentDate.AddDays(-1)), CancellationToken.None);
        Assert.IsAssignableFrom<ProblemDetails>(Assert.IsType<ObjectResult>(beforeEnrollment).Value);
        var valid = await controller.Create(new StudentStatusChangeRequest(StudentStatusChangeType.Enlistment,
            "应征入伍申请保留学籍", fixture.CurrentTerm.Id, ServiceStartDate: new DateOnly(2026, 9, 10)), CancellationToken.None);
        Assert.IsType<CreatedResult>(valid);
        Assert.Equal(new DateOnly(2026, 9, 10), (await fixture.Db.StudentStatusChanges.SingleAsync()).ServiceStartDate);
    }

    [Fact]
    public async Task Discharge_reports_keep_history_and_resumption_uses_latest_reported_date()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        fixture.Student.Status = StudentStatus.Retained;
        var enlistment = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Enlistment,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Retained, Reason = "应征入伍",
            State = StudentStatusChangeState.Approved, ServiceStartDate = today.AddMonths(-4), ApprovedAt = DateTime.UtcNow.AddMonths(-4) };
        fixture.Db.StudentStatusChanges.Add(enlistment);
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        Assert.IsAssignableFrom<ProblemDetails>(Assert.IsType<ObjectResult>(await controller.ReportMyDischarge(
            new StudentDischargeReportRequest(today.AddDays(1), null), CancellationToken.None)).Value);
        var firstDate = today.AddMonths(-2);
        var correctedDate = today.AddMonths(-1);
        Assert.IsType<CreatedResult>(await controller.ReportMyDischarge(new StudentDischargeReportRequest(firstDate, "首次登记"), CancellationToken.None));
        Assert.IsType<CreatedResult>(await controller.ReportMyDischarge(new StudentDischargeReportRequest(correctedDate, "更正日期"), CancellationToken.None));
        Assert.Equal(2, await fixture.Db.StudentMilitaryDischargeReports.CountAsync());
        var options = Assert.IsType<OkObjectResult>(await controller.GetOptions(CancellationToken.None));
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(options.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Assert.Equal(correctedDate.ToString("yyyy-MM-dd"), json.RootElement.GetProperty("dischargeDate").GetString());
        Assert.Equal(correctedDate.AddYears(2).ToString("yyyy-MM-dd"), json.RootElement.GetProperty("retainedUntil").GetString());
        Assert.Equal(StudentStatus.Retained, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
        var invalid = new StudentStatusChangeRequest(StudentStatusChangeType.Resumption, "退役后申请恢复学籍", fixture.CurrentTerm.Id,
            fixture.Student.AdministrativeClassId, DischargeDate: firstDate);
        Assert.IsType<ConflictObjectResult>(await controller.Create(invalid, CancellationToken.None));
        var valid = invalid with { DischargeDate = correctedDate };
        Assert.IsType<CreatedResult>(await controller.Create(valid, CancellationToken.None));
        var resumption = await fixture.Db.StudentStatusChanges.SingleAsync(x => x.Type == StudentStatusChangeType.Resumption);
        resumption.State = StudentStatusChangeState.CollegeApproved;
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<CreatedResult>(await controller.ReportMyDischarge(new StudentDischargeReportRequest(today, "再次更正"), CancellationToken.None));
        var reviewer = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<ConflictObjectResult>(await reviewer.Review(resumption.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(StudentStatus.Retained, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
    }

    [Fact]
    public async Task Staff_discharge_report_respects_student_college_scope()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        fixture.Student.Status = StudentStatus.Retained;
        fixture.Db.StudentStatusChanges.Add(new StudentStatusChange { StudentId = fixture.Student.Id,
            Type = StudentStatusChangeType.Enlistment, OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Retained,
            Reason = "入伍", State = StudentStatusChangeState.Approved, ServiceStartDate = today.AddMonths(-3), ApprovedAt = DateTime.UtcNow.AddMonths(-3) });
        await fixture.Db.SaveChangesAsync();
        var outsider = new StudentStatusChangesController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.ReportStudentDischarge(fixture.Student.Id,
            new StudentDischargeReportRequest(today, null), CancellationToken.None));
        var scope = new CollegeDataScope(fixture.CurrentCourse.CollegeId);
        var authorized = new StudentStatusChangesController(fixture.Db, scope);
        Assert.IsType<CreatedResult>(await authorized.ReportStudentDischarge(fixture.Student.Id,
            new StudentDischargeReportRequest(today.AddDays(-1), "代为登记"), CancellationToken.None));
        Assert.IsType<CreatedResult>(await authorized.ReportStudentDischarge(fixture.Student.Id,
            new StudentDischargeReportRequest(today, "更正登记"), CancellationToken.None));
        Assert.All(await fixture.Db.StudentMilitaryDischargeReports.ToListAsync(), report => Assert.Equal(scope.Current.UserId, report.ReportedByUserId));
        var deadlines = Assert.IsType<OkObjectResult>(await authorized.GetDischargeDeadlines(CancellationToken.None));
        using var deadlineJson = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(deadlines.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Assert.Equal(1, deadlineJson.RootElement.GetArrayLength());
        Assert.Equal(fixture.Student.Id, deadlineJson.RootElement[0].GetProperty("studentId").GetGuid());
        Assert.Equal(today.ToString("yyyy-MM-dd"), deadlineJson.RootElement[0].GetProperty("dischargeDate").GetString());
        var otherDeadlines = Assert.IsType<OkObjectResult>(await outsider.GetDischargeDeadlines(CancellationToken.None));
        using var otherJson = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(otherDeadlines.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        Assert.Equal(0, otherJson.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Resumption_does_not_add_missed_target_class_tasks_from_leave_period()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        fixture.Student.Status = StudentStatus.Suspended;
        var previousTerm = new AcademicTerm { Code = "2025-2", Name = "上学期", AcademicYear = "2025-2026",
            Season = TermSeason.Spring, StartDate = new DateOnly(2026, 2, 20), EndDate = new DateOnly(2026, 7, 1) };
        var targetClass = new AdministrativeClass { Code = "CS2027-X", Name = "复学班", Grade = 2027,
            MajorId = (await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId))!.MajorId };
        var missedTask = new TeachingTask { TaskNumber = "PAST-1", Name = "休学期间课程", CourseId = fixture.CurrentCourse.Id,
            AcademicTermId = previousTerm.Id, Capacity = 30,
            Classes = [new TeachingTaskClass { AdministrativeClassId = targetClass.Id }] };
        var leave = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "休学", State = StudentStatusChangeState.Approved,
            AffectedTermId = previousTerm.Id, ApprovedAt = DateTime.UtcNow.AddMonths(-3) };
        var resume = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Resumption,
            OriginalStatus = StudentStatus.Suspended, TargetStatus = StudentStatus.Active, Reason = "复学", State = StudentStatusChangeState.CollegeApproved,
            AffectedTermId = fixture.CurrentTerm.Id, OriginalClassId = fixture.Student.AdministrativeClassId, TargetClassId = targetClass.Id };
        fixture.Db.AddRange(previousTerm, targetClass, missedTask, leave, resume);
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await controller.Review(resume.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Contains(await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync(), x => x.TeachingTaskId == missedTask.Id);
        Assert.Empty(await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.ForTask(fixture.Db, missedTask.Id).ToListAsync());
    }

    [Fact]
    public async Task Tasks_added_after_resumption_are_excluded_when_their_term_falls_in_leave()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var leaveTerm = new AcademicTerm { Code = "2025-2-LATE", Name = "休学学期", AcademicYear = "2025-2026",
            Season = TermSeason.Spring, StartDate = new DateOnly(2026, 2, 20), EndDate = new DateOnly(2026, 7, 1) };
        var leave = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "休学",
            State = StudentStatusChangeState.Approved, AffectedTermId = leaveTerm.Id, ApprovedAt = DateTime.UtcNow.AddMonths(-3) };
        var resumption = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Resumption,
            OriginalStatus = StudentStatus.Suspended, TargetStatus = StudentStatus.Active, Reason = "复学",
            State = StudentStatusChangeState.Approved, AffectedTermId = fixture.CurrentTerm.Id, ApprovedAt = DateTime.UtcNow.AddMonths(-1) };
        var lateTask = new TeachingTask { TaskNumber = "LATE-TASK", Name = "之后补建的教学班", CourseId = fixture.CurrentCourse.Id,
            AcademicTermId = leaveTerm.Id, Capacity = 30, Status = TeachingTaskStatus.Published,
            Classes = [new TeachingTaskClass { AdministrativeClassId = fixture.Student.AdministrativeClassId }] };
        var unrelatedTask = new TeachingTask { TaskNumber = "UNRELATED-TASK", Name = "无关联教学班", CourseId = fixture.SubstituteCourse.Id,
            AcademicTermId = leaveTerm.Id, Capacity = 30, Status = TeachingTaskStatus.Published };
        var completedCourse = new Course { Code = "DONE", Name = "已完成课程", CollegeId = fixture.CurrentCourse.CollegeId };
        var completedTask = new TeachingTask { TaskNumber = "DONE-TASK", Name = "已完成教学班", CourseId = completedCourse.Id,
            AcademicTermId = leaveTerm.Id, Capacity = 30, Status = TeachingTaskStatus.Closed,
            Classes = [new TeachingTaskClass { AdministrativeClassId = fixture.Student.AdministrativeClassId }] };
        var completedSheet = new GradeSheet { TeachingTaskId = completedTask.Id, Status = GradeSheetStatus.Published,
            PublishedAt = DateTime.UtcNow.AddMonths(-4), Records = [new GradeRecord { StudentId = fixture.Student.Id,
                TotalScore = 87, IsPassed = true, CreatedAt = DateTime.UtcNow.AddMonths(-5), PublishedAt = DateTime.UtcNow.AddMonths(-4) }] };
        var lateGradeCourse = new Course { Code = "LATE-GRADE", Name = "休学后发布成绩", CollegeId = fixture.CurrentCourse.CollegeId };
        var lateGradeTask = new TeachingTask { TaskNumber = "LATE-GRADE-TASK", Name = "休学后发布成绩的教学班", CourseId = lateGradeCourse.Id,
            AcademicTermId = leaveTerm.Id, Capacity = 30, Status = TeachingTaskStatus.Published,
            Classes = [new TeachingTaskClass { AdministrativeClassId = fixture.Student.AdministrativeClassId }] };
        var lateGradeSheet = new GradeSheet { TeachingTaskId = lateGradeTask.Id, Status = GradeSheetStatus.Published,
            PublishedAt = DateTime.UtcNow.AddMonths(-4), Records = [new GradeRecord { StudentId = fixture.Student.Id,
                TotalScore = 80, IsPassed = true, PublishedAt = DateTime.UtcNow.AddMonths(-2) }] };
        fixture.Db.AddRange(leaveTerm, leave, resumption, lateTask, unrelatedTask, completedCourse, completedTask,
            completedSheet, lateGradeCourse, lateGradeTask, lateGradeSheet);
        await fixture.Db.SaveChangesAsync();
        var query = Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.ForTask(fixture.Db, lateTask.Id);
        Assert.Empty(await query.ToListAsync());
        Assert.Single(await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.ForTask(fixture.Db, fixture.CurrentTask.Id).ToListAsync());
        Assert.Single(await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.ForTask(fixture.Db, completedTask.Id).ToListAsync());
        Assert.Empty(await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.ForTask(fixture.Db, lateGradeTask.Id).ToListAsync());
        var taskIds = await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.TaskIdsForStudent(fixture.Db, fixture.Student.Id).ToListAsync();
        Assert.DoesNotContain(lateTask.Id, taskIds);
        Assert.Contains(fixture.CurrentTask.Id, taskIds);
        var roster = await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.LoadForTasksAsync(fixture.Db,
            [lateTask.Id, fixture.CurrentTask.Id, completedTask.Id], CancellationToken.None);
        Assert.DoesNotContain(roster, x => x.TeachingTaskId == lateTask.Id && x.StudentId == fixture.Student.Id);
        Assert.Contains(roster, x => x.TeachingTaskId == fixture.CurrentTask.Id && x.StudentId == fixture.Student.Id);
        Assert.Contains(roster, x => x.TeachingTaskId == completedTask.Id && x.StudentId == fixture.Student.Id);
        var studentClass = await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId);
        fixture.Db.CurriculumPlans.Add(new CurriculumPlan { MajorId = studentClass!.MajorId, Name = "复学方案", Version = "1",
            EffectiveGrade = studentClass.Grade, Status = CurriculumPlanStatus.Published,
            Modules = [new CurriculumModule { Code = "M", Name = "模块", Courses = [new CurriculumCourse {
                CourseId = fixture.CurrentCourse.Id, RecommendedSemester = 1, Type = CurriculumCourseType.Required },
                new CurriculumCourse { CourseId = fixture.SubstituteCourse.Id, RecommendedSemester = 2, Type = CurriculumCourseType.Required }] }] });
        await fixture.Db.SaveChangesAsync();
        var curriculum = new StudentCurriculumController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var curriculumResult = Assert.IsType<OkObjectResult>(await curriculum.GetMine(CancellationToken.None));
        using var curriculumJson = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(curriculumResult.Value,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        var course = curriculumJson.RootElement.GetProperty("plan").GetProperty("modules")[0].GetProperty("courses")[0];
        Assert.True(course.GetProperty("isCatchUp").GetBoolean());
        Assert.False(course.GetProperty("hasFailedAttempt").GetBoolean());
        Assert.False(curriculumJson.RootElement.GetProperty("plan").GetProperty("modules")[0].GetProperty("courses")[1].GetProperty("isCatchUp").GetBoolean());
        fixture.Db.StudentStatusChanges.Add(new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Suspended, Reason = "再次休学",
            State = StudentStatusChangeState.Approved, AffectedTermId = fixture.CurrentTerm.Id, ApprovedAt = DateTime.UtcNow });
        await fixture.Db.SaveChangesAsync();
        Assert.Empty(await Jiaowu.Api.Infrastructure.Teaching.TeachingTaskRosterQuery.ForTask(fixture.Db, fixture.CurrentTask.Id).ToListAsync());
    }

    [Fact]
    public async Task Demotion_removes_original_class_tasks_but_keeps_shared_tasks_and_enrollment_year()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var originalClass = await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId);
        var targetClass = new AdministrativeClass { Code = "CS2027-D", Name = "降级班", Grade = 2027, MajorId = originalClass!.MajorId };
        var sharedTask = new TeachingTask { TaskNumber = "SHARED", Name = "共用教学班", CourseId = fixture.SubstituteCourse.Id,
            AcademicTermId = fixture.CurrentTerm.Id, Capacity = 30, Classes = [
                new TeachingTaskClass { AdministrativeClassId = originalClass.Id },
                new TeachingTaskClass { AdministrativeClassId = targetClass.Id }] };
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Demotion,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Active, Reason = "降级申请", State = StudentStatusChangeState.CollegeApproved,
            AffectedTermId = fixture.CurrentTerm.Id, OriginalClassId = originalClass.Id, TargetClassId = targetClass.Id };
        fixture.Db.AddRange(targetClass, sharedTask, change);
        await fixture.Db.SaveChangesAsync();
        var controller = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await controller.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        var student = await fixture.Db.Students.FindAsync(fixture.Student.Id);
        Assert.Equal(targetClass.Id, student!.AdministrativeClassId);
        Assert.Equal(2026, student.EnrollmentYear);
        var effects = await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync();
        Assert.Contains(effects, x => x.TeachingTaskId == fixture.CurrentTask.Id);
        Assert.DoesNotContain(effects, x => x.TeachingTaskId == sharedTask.Id);
    }

    [Fact]
    public async Task Same_college_major_transfer_records_new_class_and_retains_original_enrollment_year()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var major = new Major { Code = "NEW", Name = "新专业", CollegeId = fixture.CurrentCourse.CollegeId, DegreeType = "工学" };
        var target = new AdministrativeClass { Code = "NEW26", Name = "新专业班", MajorId = major.Id, Grade = 2026 };
        fixture.Db.AddRange(major, target);
        await fixture.Db.SaveChangesAsync();
        var applicant = new StudentStatusChangesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        Assert.IsType<CreatedResult>(await applicant.Create(new StudentStatusChangeRequest(StudentStatusChangeType.MajorTransfer,
            "申请转入本学院的新专业", fixture.CurrentTerm.Id, target.Id), CancellationToken.None));
        var change = await fixture.Db.StudentStatusChanges.SingleAsync();
        change.State = StudentStatusChangeState.CollegeApproved;
        await fixture.Db.SaveChangesAsync();
        var reviewer = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        Assert.IsType<NoContentResult>(await reviewer.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        var student = await fixture.Db.Students.FindAsync(fixture.Student.Id);
        Assert.Equal(target.Id, student!.AdministrativeClassId);
        Assert.Equal(2026, student.EnrollmentYear);
        Assert.Contains(await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync(), x => x.TeachingTaskId == fixture.CurrentTask.Id);
    }

    [Fact]
    public async Task Cross_college_transfer_requires_receiving_college_approval_before_final_review()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var college = new College { Code = "OTHER-C", Name = "其他学院" };
        var major = new Major { Code = "OTHER-M", Name = "其他专业", CollegeId = college.Id, DegreeType = "工学" };
        var target = new AdministrativeClass { Code = "OTHER-26", Name = "其他班", MajorId = major.Id, Grade = 2026 };
        fixture.Db.AddRange(college, major, target);
        await fixture.Db.SaveChangesAsync();
        var applicant = new StudentStatusChangesController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var result = await applicant.Create(new StudentStatusChangeRequest(StudentStatusChangeType.MajorTransfer,
            "申请转入其他学院专业", fixture.CurrentTerm.Id, target.Id), CancellationToken.None);
        Assert.IsType<CreatedResult>(result);
        var change = await fixture.Db.StudentStatusChanges.SingleAsync();
        change.State = StudentStatusChangeState.CollegeApproved;
        await fixture.Db.SaveChangesAsync();
        var originalCollege = new StudentStatusChangesController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var receivingCollege = new StudentStatusChangesController(fixture.Db, new CollegeDataScope(college.Id));
        var reviewer = new StudentStatusChangesController(fixture.Db, new ManagerDataScope());
        var pageResponse = await receivingCollege.Get(token: CancellationToken.None);
        var page = Assert.IsType<StudentStatusChangePage>(Assert.IsType<OkObjectResult>(pageResponse.Result).Value);
        Assert.Single(page.Items);
        Assert.Equal(1, page.ActionableTotal);
        var receivingPending = await new ApprovalsController(fixture.Db, new CollegeDataScope(college.Id)).GetPending(1, 20, CancellationToken.None, type: "StudentStatusChange");
        var receivingPage = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(receivingPending.Result).Value);
        Assert.Equal("receivingCollege", Assert.Single(receivingPage.Items).Stage);
        var finalPending = await new ApprovalsController(fixture.Db, new ManagerDataScope()).GetPending(1, 20, CancellationToken.None, type: "StudentStatusChange");
        Assert.Empty(Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(finalPending.Result).Value).Items);
        var wrongCollegePending = await new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId)).GetPending(1, 20, CancellationToken.None, type: "StudentStatusChange");
        Assert.Empty(Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(wrongCollegePending.Result).Value).Items);
        Assert.IsType<ForbidResult>(await originalCollege.ReviewReceivingCollege(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await reviewer.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.IsType<NoContentResult>(await receivingCollege.ReviewReceivingCollege(change.Id, new StudentStatusReviewRequest(true, "同意接收"), CancellationToken.None));
        finalPending = await new ApprovalsController(fixture.Db, new ManagerDataScope()).GetPending(1, 20, CancellationToken.None, type: "StudentStatusChange");
        Assert.Equal("final", Assert.Single(Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(finalPending.Result).Value).Items).Stage);
        Assert.IsType<NoContentResult>(await reviewer.Review(change.Id, new StudentStatusReviewRequest(true, null), CancellationToken.None));
        Assert.Equal(target.Id, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.AdministrativeClassId);
        Assert.Equal(college.Id, (await fixture.Db.StudentStatusChanges.SingleAsync()).ReceivingCollegeId);
    }

    [Fact]
    public async Task Receiving_college_can_reject_a_transfer_with_a_reason()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var college = new College { Code = "RECV", Name = "转入学院" };
        var major = new Major { Code = "RECV-M", Name = "转入专业", CollegeId = college.Id, DegreeType = "工学" };
        var target = new AdministrativeClass { Code = "RECV-26", Name = "转入班", MajorId = major.Id, Grade = 2026 };
        var change = new StudentStatusChange { StudentId = fixture.Student.Id, Type = StudentStatusChangeType.MajorTransfer,
            OriginalStatus = StudentStatus.Active, TargetStatus = StudentStatus.Active, Reason = "转专业申请",
            State = StudentStatusChangeState.CollegeApproved, AffectedTermId = fixture.CurrentTerm.Id,
            OriginalClassId = fixture.Student.AdministrativeClassId, TargetClassId = target.Id };
        fixture.Db.AddRange(college, major, target, change);
        await fixture.Db.SaveChangesAsync();
        var receiver = new StudentStatusChangesController(fixture.Db, new CollegeDataScope(college.Id));
        Assert.IsType<NoContentResult>(await receiver.ReviewReceivingCollege(change.Id, new StudentStatusReviewRequest(false, "不符合接收条件"), CancellationToken.None));
        var saved = await fixture.Db.StudentStatusChanges.SingleAsync();
        Assert.Equal(StudentStatusChangeState.Rejected, saved.State);
        Assert.Equal("不符合接收条件", saved.ReceivingCollegeReviewComment);
        var rejection = await fixture.Db.StudentStatusChangeEvents.SingleAsync(x => x.StudentStatusChangeId == saved.Id);
        Assert.Equal(StudentStatusChangeState.CollegeApproved, rejection.FromState);
        Assert.Equal(StudentStatusChangeState.Rejected, rejection.ToState);
        Assert.Equal(saved.ReceivingCollegeReviewerId, rejection.ActorUserId);
        Assert.Equal(saved.ReceivingCollegeReviewedAt, rejection.OccurredAt);
        Assert.Equal(saved.ReceivingCollegeReviewComment, rejection.Comment);
        Assert.False(await fixture.Db.ApprovalReviewEvents.AnyAsync(x => x.ApprovalId == saved.Id));
        Assert.Equal(StudentStatus.Active, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Status);
        Assert.Empty(await fixture.Db.StudentStatusChangeCourseEffects.ToListAsync());
    }

    [Fact]
    public async Task Legacy_student_status_progress_discloses_missing_history()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var change = new StudentStatusChange
        {
            StudentId = fixture.Student.Id, Reason = "历史申请", State = StudentStatusChangeState.CollegeApproved,
            SubmittedAt = DateTime.UtcNow.AddDays(-2), ReviewedAt = DateTime.UtcNow.AddDays(-1), ReviewComment = "最近一次意见"
        };
        fixture.Db.StudentStatusChanges.Add(change);
        await fixture.Db.SaveChangesAsync();
        var response = await fixture.Controller.GetProgress("StudentStatusChange", change.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.True(progress.HistoryIncomplete);
        Assert.Equal(new[] { "submitted", "legacyReviewed" }, progress.Steps.Select(x => x.Kind));
        Assert.Equal("最近一次意见", progress.Steps[1].Comment);
    }

    [Fact]
    public async Task Grade_change_submission_checks_assignment_and_notifies_only_course_college()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var reviewers = await AddCourseReviewersAsync(fixture);
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "grade-teacher", DisplayName = "Teacher" };
        var teacher = new Teacher { TeacherNumber = "GM-01", Name = "Teacher", CollegeId = fixture.CurrentCourse.CollegeId, UserId = user.Id };
        fixture.CurrentTask.Teachers.Add(new TeachingTaskTeacher { TeacherId = teacher.Id });
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Published };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id, TotalScore = 60 };
        db.AddRange(user, teacher, sheet, record);
        await db.SaveChangesAsync();

        var request = new GradeModRequest(record.Id, 80, "Correction");
        foreach (var outsider in new ICurrentUserDataScope[] { new TeacherDataScope(Guid.NewGuid()),
            new CollegeDataScope(Guid.NewGuid()), new MissingCollegeDataScope() })
            Assert.IsType<NotFoundResult>(await new ApprovalsController(db, outsider).ApplyGradeMod(request, default));
        Assert.Empty(await db.GradeModifications.ToListAsync());
        var controller = new ApprovalsController(db, new TeacherDataScope(user.Id));
        var options = Assert.IsType<OkObjectResult>(await controller.GetGradeRecordsForMod(default));
        Assert.Equal(record.Id, Assert.Single(Assert.IsType<List<GradeChangeOption>>(options.Value)).Id);
        var windows = new ApprovalApplicationWindowsController(db);
        Assert.IsType<NoContentResult>(await windows.Put("GradeModification", new(null, DateTimeOffset.UtcNow.AddDays(-1)), default));
        Assert.IsType<ConflictObjectResult>(await controller.ApplyGradeMod(request, default));
        Assert.False(await db.GradeModifications.AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());
        Assert.IsType<NoContentResult>(await windows.Put("GradeModification", new(null, null), default));
        Assert.IsType<CreatedResult>(await controller.ApplyGradeMod(request, default));
        Assert.IsType<ConflictObjectResult>(await controller.ApplyGradeMod(request, default));
        var change = await db.GradeModifications.SingleAsync();
        Assert.Equal(user.Id, change.ApplicantUserId);
        var ids = await db.Notifications.Where(x => x.LinkUrl == $"/approvals?tab=pending&type=GradeModification&id={change.Id}")
            .Select(x => x.UserId).ToListAsync();
        Assert.Equal(new[] { reviewers.College, reviewers.Both }.Order(), ids.Order());
    }

    [Fact]
    public void Grade_change_submission_scope_translates_with_mysql()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=jiaowu;").Options);
        var teacher = new ApprovalQueryScope(db, new TeacherDataScope(Guid.NewGuid()).Current);
        var college = new ApprovalQueryScope(db, new CollegeDataScope(Guid.NewGuid()).Current);
        Assert.Contains("TeachingTaskTeachers", teacher.GradeChangeRecords.ToQueryString());
        Assert.Contains("CollegeId", college.GradeChangeRecords.ToQueryString());
        var pendingSql = college.PendingGradeModifications.Where(x => x.Id == Guid.Empty).ToQueryString();
        Assert.Contains("CollegeId", pendingSql);
        Assert.Contains("Status", pendingSql);
        Assert.Contains("WHERE", pendingSql);
    }

    [Fact]
    public async Task Grade_final_concurrency_conflict_rolls_back_score_appeal_and_review_event()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Published };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id, TotalScore = 60 };
        var change = new GradeModification
        {
            GradeRecordId = record.Id, ApplicantUserId = fixture.Student.UserId!.Value, Reason = "Correction",
            CurrentScore = 60, RequestedScore = 75, Status = GradeModificationStatus.CollegeApproved
        };
        var appeal = new GradeAppeal
        {
            GradeRecordId = record.Id, StudentId = fixture.Student.Id, Reason = "Review",
            GradeModificationId = change.Id, Status = GradeAppealStatus.ModificationPending
        };
        db.AddRange(sheet, record, change, appeal);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER stale_grade BEFORE UPDATE ON GradeRecords
            BEGIN SELECT RAISE(IGNORE); END;
            """);

        var controller = new ApprovalsController(db, new ManagerDataScope());
        var result = Assert.IsType<ConflictObjectResult>(await controller.FinalApproveGradeMod(change.Id, default));
        Assert.Equal(409, Assert.IsType<ProblemDetails>(result.Value).Status);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(60m, (await db.GradeRecords.SingleAsync()).TotalScore);
        Assert.Equal(GradeModificationStatus.CollegeApproved, (await db.GradeModifications.SingleAsync()).Status);
        Assert.Equal(GradeAppealStatus.ModificationPending, (await db.GradeAppeals.SingleAsync()).Status);
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());
        Assert.False(await db.CourseGradeStatisticsRefreshJobs.AnyAsync());
    }

    [Fact]
    public async Task Grade_final_review_rolls_back_when_refresh_job_cannot_be_saved()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id, Status = GradeSheetStatus.Published };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id, TotalScore = 60 };
        var change = new GradeModification
        {
            GradeRecordId = record.Id, ApplicantUserId = fixture.Student.UserId!.Value, Reason = "Correction",
            CurrentScore = 60, RequestedScore = 75, Status = GradeModificationStatus.CollegeApproved
        };
        var year = fixture.Student.EnrollmentYear;
        var audit = new GraduationAuditBatch { Name = "draft", EnrollmentYear = year };
        var award = new DegreeAwardBatch { Name = "draft", DegreeName = "BSc", EnrollmentYear = year };
        var other = new GraduationAuditBatch { Name = "other", EnrollmentYear = year + 1 };
        db.AddRange(sheet, record, change, audit, award, other);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER reject_refresh BEFORE INSERT ON CourseGradeStatisticsRefreshJobs BEGIN SELECT RAISE(ABORT, 'refresh failed'); END;");
        var cache = new GradeCache(db);
        var controller = new ApprovalsController(db, new ManagerDataScope(), new StudentAcademicStatisticsService(db, cache));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => controller.FinalApproveGradeMod(change.Id, default));
        Assert.Contains("refresh failed", error.InnerException?.Message);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(60m, (await db.GradeRecords.SingleAsync()).TotalScore);
        Assert.Equal(GradeModificationStatus.CollegeApproved, (await db.GradeModifications.SingleAsync()).Status);
        Assert.False(await db.ApprovalReviewEvents.AnyAsync(x => x.ApprovalId == change.Id));
        Assert.False(await db.Notifications.AnyAsync());

        Assert.Empty(cache.Invalidated);
        Assert.False(await db.StudentAcademicStatistics.AnyAsync());
        Assert.False(await db.BackgroundJobOutboxMessages.AnyAsync());
        Assert.False(await db.GraduationAuditBatches.AnyAsync(x => x.CalculationStatus == AuditCalculationStatus.Queued));
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_refresh");
        Assert.IsType<NoContentResult>(await controller.FinalApproveGradeMod(change.Id, default));
        Assert.IsType<ConflictObjectResult>(await controller.FinalApproveGradeMod(change.Id, default));
        Assert.Equal(75m, (await db.GradeRecords.AsNoTracking().SingleAsync()).TotalScore);
        Assert.Single(await db.ApprovalReviewEvents.Where(x => x.ApprovalId == change.Id).ToListAsync());
        var job = Assert.Single(await db.CourseGradeStatisticsRefreshJobs.ToListAsync());
        Assert.Equal(AppCacheTags.StudentAcademicStatistics, Assert.Single(cache.Invalidated));
        Assert.True(await db.StudentAcademicStatistics.AnyAsync(x => x.StudentId == fixture.Student.Id));
        var messages = await db.BackgroundJobOutboxMessages.ToDictionaryAsync(x => x.JobKind);
        Assert.Equal(3, messages.Count);
        Assert.Equal(job.Id, messages[BackgroundJobKind.CourseGradeStatisticsRefresh].JobId);
        Assert.Equal(audit.Id, messages[BackgroundJobKind.GraduationAuditCalculation].JobId);
        Assert.Equal(award.Id, messages[BackgroundJobKind.DegreeAwardCalculation].JobId);
    }

    private sealed class GradeCache(AppDbContext db) : IAppCache
    {
        public List<string> Invalidated { get; } = [];

        public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
        {
            Assert.Null(db.Database.CurrentTransaction);
            Invalidated.Add(tag);
            return ValueTask.CompletedTask;
        }

        public Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory,
            AppCacheProfile profile, IReadOnlyCollection<string> tags, CancellationToken cancellationToken) =>
            factory(cancellationToken);
    }

    [Fact]
    public async Task Grade_review_rechecks_the_persisted_stage_and_keeps_the_event_and_notice_consistent()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id, TotalScore = 60 };
        var change = new GradeModification
        {
            GradeRecordId = record.Id, ApplicantUserId = fixture.Student.UserId!.Value,
            Reason = "Correction", CurrentScore = 60, RequestedScore = 75
        };
        db.AddRange(sheet, record, change);
        await db.SaveChangesAsync();
        var college = new ApprovalsController(db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var manager = new ManagerDataScope();
        var final = new ApprovalsController(db, manager);
        var outside = new ApprovalsController(db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outside.CollegeApproveGradeMod(change.Id, default));
        Assert.IsType<NotFoundResult>(await outside.RejectGradeMod(change.Id, new ReviewBody("outside"), default));
        Assert.IsType<ConflictObjectResult>(await final.FinalApproveGradeMod(change.Id, default));
        Assert.IsType<OkObjectResult>((await college.GetPendingItem("GradeModification", change.Id, default)).Result);

        // Simulate a different request advancing the database while this context still tracks the old stage.
        await db.GradeModifications.Where(x => x.Id == change.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, GradeModificationStatus.CollegeApproved));
        Assert.IsType<NotFoundResult>((await college.GetPendingItem("GradeModification", change.Id, default)).Result);
        Assert.IsType<ConflictObjectResult>(await college.RejectGradeMod(change.Id, new ReviewBody("late"), default));
        Assert.IsType<ConflictObjectResult>(await college.CollegeApproveGradeMod(change.Id, default));
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());

        var pending = await final.GetPendingItem("GradeModification", change.Id, default);
        Assert.Equal("final", Assert.IsType<ApprovalItem>(Assert.IsType<OkObjectResult>(pending.Result).Value).Stage);
        Assert.IsType<NoContentResult>(await final.RejectGradeMod(change.Id, new ReviewBody("  "), default));
        Assert.IsType<ConflictObjectResult>(await final.FinalApproveGradeMod(change.Id, default));
        var saved = await db.GradeModifications.AsNoTracking().SingleAsync();
        var decision = await db.ApprovalReviewEvents.AsNoTracking().SingleAsync();
        Assert.Equal(GradeModificationStatus.Rejected, saved.Status);
        Assert.Equal("final", decision.Stage);
        Assert.False(decision.Approved);
        Assert.Equal(saved.FinalReviewedAt, decision.ReviewedAt);
        Assert.Equal(manager.Current.UserId, decision.ReviewerUserId);
        Assert.Equal(saved.FinalReviewedByUserId, decision.ReviewerUserId);
        Assert.Equal(saved.ReviewComment, decision.Comment);
        Assert.Equal(60m, (await db.GradeRecords.AsNoTracking().SingleAsync()).TotalScore);
        var notice = await db.Notifications.AsNoTracking().Include(x => x.Translations).SingleAsync();
        Assert.Equal(change.ApplicantUserId, notice.UserId);
        Assert.False(string.IsNullOrWhiteSpace(notice.Content));
        var english = Assert.Single(notice.Translations, x => x.Culture == "en-US");
        Assert.False(string.IsNullOrWhiteSpace(english.Content));
        Assert.NotEqual(notice.Content, english.Content);
    }

    [Fact]
    public async Task Grade_change_review_history_records_each_decision_and_its_comment()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id };
        var change = new GradeModification { GradeRecordId = record.Id, ApplicantUserId = fixture.Student.UserId!.Value, Reason = "更正", CurrentScore = 60, RequestedScore = 75 };
        fixture.Db.AddRange(sheet, record, change);
        await fixture.Db.SaveChangesAsync();
        var manager = new ManagerDataScope();
        var controller = new ApprovalsController(fixture.Db, manager);
        Assert.IsType<NoContentResult>(await controller.CollegeApproveGradeMod(change.Id, CancellationToken.None));
        Assert.IsType<NoContentResult>(await controller.RejectGradeMod(change.Id, new ReviewBody("校级驳回"), CancellationToken.None));
        var events = await fixture.Db.ApprovalReviewEvents.AsNoTracking().Where(x => x.Type == "GradeModification" && x.ApprovalId == change.Id).OrderBy(x => x.ReviewedAt).ToListAsync();
        Assert.Equal(2, events.Count);
        Assert.True(events[0].Approved);
        Assert.False(events[1].Approved);
        Assert.Equal(new[] { "college", "final" }, events.Select(x => x.Stage));
        Assert.Equal("校级驳回", events[1].Comment);
        var reviewed = await controller.GetReviewed(ct: CancellationToken.None);
        var items = Assert.IsType<ApprovalReviewedResult>(Assert.IsType<OkObjectResult>(reviewed.Result).Value).Items;
        Assert.Equal(2, items.Count(x => x.Type == "GradeModification" && x.Id == change.Id));
    }

    [Fact]
    public async Task Grade_change_progress_keeps_college_and_final_decisions_distinct()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var sheet = new GradeSheet { TeachingTaskId = fixture.CurrentTask.Id };
        var record = new GradeRecord { GradeSheetId = sheet.Id, StudentId = fixture.Student.Id };
        var submitted = DateTime.UtcNow.AddDays(-1);
        var change = new GradeModification
        {
            GradeRecordId = record.Id, ApplicantUserId = Guid.NewGuid(), Reason = "更正依据",
            CurrentScore = 60, RequestedScore = 75,
            Status = GradeModificationStatus.Rejected, SubmittedAt = submitted,
            CollegeReviewedAt = submitted.AddHours(1), FinalReviewedAt = submitted.AddHours(2),
            ReviewComment = "校级未通过"
        };
        fixture.Db.AddRange(sheet, record, change);
        await fixture.Db.SaveChangesAsync();
        var controller = new ApprovalsController(fixture.Db, new ManagerDataScope());
        var response = await controller.GetProgress("GradeModification", change.Id, CancellationToken.None);
        var result = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(new[] { "submitted", "collegeApproved", "finalRejected" }, result.Steps.Select(x => x.Kind));
        Assert.Null(result.Steps[1].Comment);
        Assert.Equal("校级未通过", result.Steps[2].Comment);
        var file = Assert.IsType<FileContentResult>(await controller.DownloadApprovalForm("GradeModification", change.Id, CancellationToken.None));
        using (var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(file.FileContents), false))
        {
            var text = word.MainDocumentPart!.Document!.Body!.InnerText;
            Assert.Contains("60", text);
            Assert.Contains("75", text);
            Assert.Contains("校级未通过", text);
        }
        Assert.IsType<NotFoundResult>(await fixture.Controller.DownloadApprovalForm("GradeModification", change.Id, CancellationToken.None));
        sheet.EvaluationMethod = GradeEvaluationMethod.PassFail;
        change.CurrentResult = GradeResult.Fail;
        change.RequestedResult = GradeResult.Pass;
        await fixture.Db.SaveChangesAsync();
        var passFailFile = Assert.IsType<FileContentResult>(await controller.DownloadApprovalForm("GradeModification", change.Id, CancellationToken.None));
        using (var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(passFailFile.FileContents), false))
            Assert.Contains("不通过", word.MainDocumentPart!.Document!.Body!.InnerText);
        var applicantWithOtherCollegeRole = new ApprovalsController(fixture.Db, new DualRoleDataScope(change.ApplicantUserId));
        Assert.IsType<OkObjectResult>((await applicantWithOtherCollegeRole.GetProgress("GradeModification", change.Id, CancellationToken.None)).Result);
        Assert.IsType<NotFoundResult>((await fixture.Controller.GetProgress("GradeModification", change.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Progress_uses_recorded_events_and_enforces_access()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var submitted = DateTime.UtcNow.AddHours(-2);
        var reviewed = submitted.AddHours(1);
        var exemption = new CourseExemption
        {
            StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id,
            Reason = "申请免修", SubmittedAt = submitted, ReviewedAt = reviewed,
            Status = ApprovalStatus.Rejected, ReviewComment = "材料不足"
        };
        fixture.Db.CourseExemptions.Add(exemption);
        await fixture.Db.SaveChangesAsync();

        var response = await fixture.Controller.GetProgress("CourseExemption", exemption.Id, CancellationToken.None);
        var progress = Assert.IsType<ApprovalProgressResponse>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal(new[] { "submitted", "rejected" }, progress.Steps.Select(x => x.Kind));
        Assert.Equal("材料不足", progress.Steps[1].Comment);
        var outsider = new ApprovalsController(fixture.Db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await outsider.GetProgress("CourseExemption", exemption.Id, CancellationToken.None)).Result);
        var otherCollege = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>((await otherCollege.GetProgress("CourseExemption", exemption.Id, CancellationToken.None)).Result);
        var dualRole = new ApprovalsController(fixture.Db, new DualRoleDataScope(fixture.Student.UserId!.Value));
        Assert.IsType<OkObjectResult>((await dualRole.GetProgress("CourseExemption", exemption.Id, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task Counselor_queue_shows_the_status_change_stage_and_type()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var counselorId = Guid.NewGuid();
        fixture.Db.Users.Add(new ApplicationUser { Id = counselorId, UserName = "counselor-test", DisplayName = "辅导员" });
        var administrativeClass = await fixture.Db.AdministrativeClasses.FindAsync(fixture.Student.AdministrativeClassId);
        administrativeClass!.CounselorUserId = counselorId;
        fixture.Db.StudentStatusChanges.Add(new StudentStatusChange
        {
            StudentId = fixture.Student.Id, Type = StudentStatusChangeType.Suspension,
            Reason = "需要休学", State = StudentStatusChangeState.Submitted
        });
        await fixture.Db.SaveChangesAsync();
        var response = await new ApprovalsController(fixture.Db, new CounselorDataScope(counselorId))
            .GetPending(1, 20, CancellationToken.None);
        var result = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(response.Result).Value);
        var item = Assert.Single(result.Items);
        Assert.Equal("counselor", item.Stage);
        Assert.Contains("休学", item.Title);
    }

    [Fact]
    public async Task Clearance_enforces_scope_required_items_and_closed_batch_state()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var manager = new GraduationClearanceController(db, new ManagerDataScope());
        var college = new GraduationClearanceController(db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var outsider = new GraduationClearanceController(db, new CollegeDataScope(Guid.NewGuid()));
        var student = new GraduationClearanceController(db, new StudentDataScope(fixture.Student.UserId!.Value));
        var create = new GraduationClearanceBatchRequest("毕业离校", 2026, null,
            [new GraduationClearanceItemRequest("COL", "学院确认", "学院", SystemRoles.CollegeAdmin.ToLowerInvariant(), true)]);
        Assert.IsType<CreatedResult>(await manager.Create(create, default));
        var item = await db.GraduationClearanceItems.SingleAsync();
        Assert.Equal(SystemRoles.CollegeAdmin, item.ResponsibleRole);
        var batchId = item.GraduationClearanceBatchId;
        var record = new GraduationClearanceRecord { GraduationClearanceItemId = item.Id, StudentId = fixture.Student.Id };
        db.Add(record);
        await db.SaveChangesAsync();

        var done = new GraduationClearanceRecordRequest(GraduationClearanceRecordStatus.Completed, "确认");
        Assert.IsType<ForbidResult>(await outsider.UpdateRecord(record.Id, done, default));
        var outside = Assert.IsType<OkObjectResult>(await outsider.GetBatch(batchId));
        Assert.Equal(0, JsonSerializer.SerializeToElement(outside.Value).GetProperty("StudentCount").GetInt32());
        var invalid = done with { Status = (GraduationClearanceRecordStatus)99 };
        var error = Assert.IsAssignableFrom<ObjectResult>(await college.UpdateRecord(record.Id, invalid, default));
        Assert.IsAssignableFrom<ProblemDetails>(error.Value);
        Assert.IsType<ConflictObjectResult>(await manager.Close(batchId, default));
        Assert.IsType<NoContentResult>(await college.UpdateRecord(record.Id, done, default));
        var otherStudent = new GraduationClearanceController(db, new StudentDataScope(Guid.NewGuid()));
        Assert.Null(Assert.IsType<OkObjectResult>(await otherStudent.GetMyClearance(default)).Value);
        var mine = Assert.IsType<OkObjectResult>(await student.GetMyClearance(default));
        Assert.Equal("确认", JsonSerializer.SerializeToElement(mine.Value).GetProperty("Items")[0].GetProperty("Notes").GetString());
        Assert.IsType<NoContentResult>(await manager.Close(batchId, default));
        Assert.IsType<ConflictObjectResult>(await manager.Generate(batchId, default));
        Assert.IsType<ConflictObjectResult>(await college.UpdateRecord(record.Id, done, default));
        Assert.IsType<ConflictObjectResult>(await manager.Close(batchId, default));
    }

    [Fact]
    public async Task Clearance_pending_only_includes_the_responsible_role()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var batch = new GraduationClearanceBatch { Name = "离校", GraduationYear = 2026 };
        var collegeItem = new GraduationClearanceItem { GraduationClearanceBatchId = batch.Id, Code = "COL", Name = "学院确认", ResponsibleUnit = "学院", ResponsibleRole = SystemRoles.CollegeAdmin };
        var academicItem = new GraduationClearanceItem { GraduationClearanceBatchId = batch.Id, Code = "ACA", Name = "教务确认", ResponsibleUnit = "教务", ResponsibleRole = SystemRoles.AcademicAdmin };
        fixture.Db.AddRange(batch, collegeItem, academicItem,
            new GraduationClearanceRecord { GraduationClearanceItemId = collegeItem.Id, StudentId = fixture.Student.Id },
            new GraduationClearanceRecord { GraduationClearanceItemId = academicItem.Id, StudentId = fixture.Student.Id });
        await fixture.Db.SaveChangesAsync();
        var controller = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var response = await controller.GetPending(1, 20, CancellationToken.None);
        var result = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(response.Result).Value);
        Assert.Equal("GraduationClearance", Assert.Single(result.Items).Type);
        Assert.Equal(1, result.Counts["GraduationClearance"]);
    }

    [Fact]
    public async Task Sqlite_route_settings_upgrade_preserves_data_and_is_repeatable()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        await fixture.Db.Database.ExecuteSqlRawAsync("DROP TABLE ApprovalRouteSettings");
        await fixture.Db.Database.ExecuteSqlRawAsync("ALTER TABLE CourseExemptions DROP COLUMN ReviewerRoleSnapshot");
        await fixture.Db.Database.ExecuteSqlRawAsync("ALTER TABLE DeferredExams DROP COLUMN ReviewerRoleSnapshot");
        await fixture.Db.Database.ExecuteSqlRawAsync("ALTER TABLE CourseSubstitutions DROP COLUMN ReviewerRoleSnapshot");
        var migrator = new DevelopmentSqliteMigrator(fixture.Db, NullLogger<DevelopmentSqliteMigrator>.Instance);
        await migrator.MigrateAsync();
        await migrator.MigrateAsync();
        fixture.Db.ChangeTracker.Clear();
        Assert.Equal(fixture.Student.Name, (await fixture.Db.Students.FindAsync(fixture.Student.Id))!.Name);
        fixture.Db.ApprovalRouteSettings.Add(new ApprovalRouteSetting { Type = "CourseExemption", ReviewerRole = "AnyManager" });
        await fixture.Db.SaveChangesAsync();
        Assert.Single(await fixture.Db.ApprovalRouteSettings.ToListAsync());
    }

    [Fact]
    public async Task Workflow_setting_uses_current_route_and_discards_failed_changes()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var manager = new ApprovalsController(db, new ManagerDataScope());
        const string type = "CourseExemption";
        var academic = new ApprovalRouteSettingRequest(SystemRoles.AcademicAdmin);
        var college = new ApprovalRouteSettingRequest(SystemRoles.CollegeAdmin);
        Assert.IsType<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(
            await manager.UpdateWorkflowSetting("Unknown", academic, default)).Value);
        Assert.IsType<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(
            await manager.UpdateWorkflowSetting(type, new(SystemRoles.Teacher), default)).Value);
        Assert.Empty(await db.ApprovalRouteSettings.ToListAsync());

        Assert.IsType<NoContentResult>(await manager.UpdateWorkflowSetting(type, academic, default));
        var stale = await db.ApprovalRouteSettings.SingleAsync();
        await db.ApprovalRouteSettings.ExecuteUpdateAsync(set => set.SetProperty(x => x.ReviewerRole, SystemRoles.CollegeAdmin));
        Assert.Equal(SystemRoles.AcademicAdmin, stale.ReviewerRole);
        Assert.IsType<NoContentResult>(await manager.UpdateWorkflowSetting(type, academic, default));
        Assert.Equal(SystemRoles.AcademicAdmin, (await db.ApprovalRouteSettings.AsNoTracking().SingleAsync()).ReviewerRole);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER fail_route BEFORE UPDATE ON ApprovalRouteSettings
            BEGIN SELECT RAISE(ABORT, 'route update failure'); END;
            """);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => manager.UpdateWorkflowSetting(type, college, default));
        Assert.Contains("route update failure", error.InnerException?.Message);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_route");
        await db.SaveChangesAsync();
        Assert.Equal(SystemRoles.AcademicAdmin, (await db.ApprovalRouteSettings.AsNoTracking().SingleAsync()).ReviewerRole);
    }

    [Fact]
    public async Task Routing_changes_only_affect_new_requests_and_are_enforced_for_review()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var setting = new ApprovalRouteSetting { Type = "CourseExemption", ReviewerRole = SystemRoles.AcademicAdmin };
        fixture.Db.ApprovalRouteSettings.Add(setting);
        await fixture.Db.SaveChangesAsync();
        Assert.IsType<CreatedResult>(await fixture.Controller.ApplyExemption(
            new ExemptionRequest(fixture.CurrentTask.Id, "申请免修"), CancellationToken.None));
        var exemption = Assert.Single(fixture.Db.CourseExemptions);
        Assert.Equal(SystemRoles.AcademicAdmin, exemption.ReviewerRoleSnapshot);
        setting.ReviewerRole = SystemRoles.CollegeAdmin;
        await fixture.Db.SaveChangesAsync();

        var college = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        Assert.IsType<ForbidResult>(await college.RejectExemption(exemption.Id, new ReviewBody("无权处理"), CancellationToken.None));
        var pending = await college.GetPending(1, 20, CancellationToken.None);
        var page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(pending.Result).Value);
        Assert.DoesNotContain(page.Items, x => x.Id == exemption.Id);
        Assert.Equal(ApprovalStatus.Submitted, exemption.Status);
    }

    [Fact]
    public async Task Pending_status_changes_are_restricted_to_the_reviewers_stage()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var collegeItem = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "学院审核", State = StudentStatusChangeState.CounselorApproved };
        var finalItem = new StudentStatusChange { StudentId = fixture.Student.Id, Reason = "校级审核", State = StudentStatusChangeState.CollegeApproved };
        fixture.Db.AddRange(collegeItem, finalItem);
        await fixture.Db.SaveChangesAsync();
        var controller = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var result = await controller.GetPending(1, 20, CancellationToken.None);
        var page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(collegeItem.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task Exemption_review_rejects_other_colleges_and_already_processed_items()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var exemption = new CourseExemption { StudentId = fixture.Student.Id, TeachingTaskId = fixture.CurrentTask.Id, Reason = "测试" };
        fixture.Db.CourseExemptions.Add(exemption);
        await fixture.Db.SaveChangesAsync();

        var outsider = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outsider.RejectExemption(exemption.Id, new ReviewBody("拒绝"), CancellationToken.None));
        var stored = fixture.Db.CourseExemptions.AsNoTracking().Where(x => x.Id == exemption.Id);
        Assert.Equal(ApprovalStatus.Submitted, (await stored.SingleAsync()).Status);
        Assert.False(await fixture.Db.ApprovalReviewEvents.AnyAsync());

        var reviewer = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        Assert.IsType<NoContentResult>(await reviewer.ApproveExemption(exemption.Id, CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await reviewer.RejectExemption(exemption.Id, new ReviewBody("重复操作"), CancellationToken.None));
        Assert.Equal(ApprovalStatus.Approved, (await stored.SingleAsync()).Status);
        var decision = await fixture.Db.ApprovalReviewEvents.SingleAsync(x => x.ApprovalId == exemption.Id);
        Assert.True(decision.Approved);
    }

    [Theory]
    [InlineData("zh-CN", "审批相关记录已发生变化，请刷新后重试。")]
    [InlineData("en-US", "The approval record has changed. Refresh and try again.")]
    public async Task AttendanceReview_ConcurrentUpdateReturnsLocalizedConflictWithoutStagedChanges(string culture, string expected)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var scope = new ManagerDataScope();
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "concurrent-reviewer", DisplayName = "Reviewer" });
        var sheet = new AttendanceSheet
        {
            TeachingTaskId = fixture.CurrentTask.Id, Name = "Attendance", AttendanceDate = DateTime.UtcNow,
            Records = [new AttendanceRecord
            {
                StudentId = fixture.Student.Id, Status = AttendanceStatus.Absent,
                AppealStatus = AttendanceAppealStatus.Pending, AppealReason = "reason"
            }]
        };
        db.AttendanceSheets.Add(sheet);
        await db.SaveChangesAsync();

        // A zero-row update makes EF report a concurrency conflict after the scoped read.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER stale_attendance BEFORE UPDATE ON AttendanceRecords
            BEGIN SELECT RAISE(IGNORE); END;
            """);
        var controller = new AttendanceController(db, scope);
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var result = await controller.ReviewAppeal(sheet.Id, fixture.Student.Id, new(true, "approved"), CancellationToken.None);
            var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ConflictObjectResult>(result).Value);
            Assert.Equal(409, problem.Status);
            Assert.Equal(expected, problem.Detail);
        }
        finally { CultureInfo.CurrentUICulture = original; }

        Assert.Empty(db.ChangeTracker.Entries());
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.False(await db.Notifications.AnyAsync());
        Assert.Equal(AttendanceAppealStatus.Pending, (await db.AttendanceRecords.SingleAsync()).AppealStatus);
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER stale_attendance");
        Assert.IsType<NoContentResult>(await controller.ReviewAppeal(sheet.Id, fixture.Student.Id, new(true, "retry"), CancellationToken.None));
        Assert.Equal("retry", (await db.ApprovalReviewEvents.SingleAsync()).Comment);
        Assert.Single(db.Notifications);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AttendanceReview_RecordsBothKeysAndNotifiesOnce(bool approved)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var scope = new ManagerDataScope();
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "attendance-reviewer", DisplayName = "Reviewer" });
        var sheet = new AttendanceSheet
        {
            TeachingTaskId = fixture.CurrentTask.Id, Name = "Attendance", AttendanceDate = DateTime.UtcNow,
            Records = [new AttendanceRecord
            {
                StudentId = fixture.Student.Id, Status = AttendanceStatus.Absent,
                AppealStatus = AttendanceAppealStatus.Pending, AppealReason = "reason"
            }]
        };
        db.AttendanceSheets.Add(sheet);
        await db.SaveChangesAsync();
        var controller = new AttendanceController(db, scope);
        var request = new AttendanceAppealReviewRequest(approved, "  response  ");
        var outsider = new AttendanceController(db, new TeacherDataScope(Guid.NewGuid()));
        Assert.IsType<ForbidResult>(await outsider.ReviewAppeal(sheet.Id, fixture.Student.Id, request, CancellationToken.None));
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.IsType<NoContentResult>(await controller.ReviewAppeal(sheet.Id, fixture.Student.Id, request, CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await controller.ReviewAppeal(sheet.Id, fixture.Student.Id, request, CancellationToken.None));
        var record = await db.AttendanceRecords.SingleAsync(x => x.AttendanceSheetId == sheet.Id);
        Assert.Equal(approved ? AttendanceStatus.Excused : AttendanceStatus.Absent, record.Status);
        var decision = await db.ApprovalReviewEvents.SingleAsync(x => x.Type == "AttendanceAppeal");
        Assert.Equal(fixture.Student.Id, decision.ApprovalId);
        Assert.Equal(sheet.Id, decision.SecondaryId);
        Assert.Equal(approved, decision.Approved);
        Assert.Equal(record.AppealReviewedAt, decision.ReviewedAt);
        Assert.Equal("response", decision.Comment);
        var notice = await db.Notifications.SingleAsync(x => x.UserId == fixture.Student.UserId);
        Assert.Contains("response", notice.Content);
    }

    [Theory]
    [InlineData(false, false, CampusRegistrationApplicationStatus.Confirmed)]
    [InlineData(false, true, CampusRegistrationApplicationStatus.Waitlisted)]
    [InlineData(true, false, CampusRegistrationApplicationStatus.PendingReview)]
    public async Task CampusApply_UsesStoredCollegeAndCapacityWithoutLoadingOtherApplications(
        bool requiresReview, bool full, CampusRegistrationApplicationStatus expected)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var userId = fixture.Student.UserId!.Value;
        var otherCollege = new College { Code = "OTHER", Name = "Other" };
        db.Colleges.Add(otherCollege);
        CampusRegistrationProject Project(string code, Guid collegeId) => new()
        {
            Code = code, Name = code, CollegeId = collegeId, Capacity = 1, RequiresReview = requiresReview,
            Status = CampusRegistrationProjectStatus.Published, CreatedByUserId = userId,
            RegistrationStartsAt = DateTime.UtcNow.AddDays(-1), RegistrationEndsAt = DateTime.UtcNow.AddDays(1)
        };
        var own = Project("OWN", fixture.CurrentCourse.CollegeId);
        var outside = Project("OUTSIDE", otherCollege.Id);
        db.AddRange(own, outside);
        if (full)
        {
            var other = new Student
            {
                StudentNumber = "202601002", Name = "Other student",
                AdministrativeClassId = fixture.Student.AdministrativeClassId, EnrollmentYear = 2026,
                EnrollmentDate = new DateOnly(2026, 9, 1)
            };
            db.CampusRegistrationApplications.Add(new CampusRegistrationApplication
            {
                Project = own, Student = other, Status = CampusRegistrationApplicationStatus.Confirmed
            });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = new CampusRegistrationsController(db, new StudentDataScope(userId));
        var ct = CancellationToken.None;
        Assert.IsType<NotFoundResult>(await controller.Apply(outside.Id, new("outside"), ct));
        var created = Assert.IsType<CreatedResult>(await controller.Apply(own.Id, new("  note  "), ct));
        Assert.Single(db.ChangeTracker.Entries<CampusRegistrationApplication>());
        Assert.IsType<ConflictObjectResult>(await controller.Apply(own.Id, new(null), ct));
        var item = await db.CampusRegistrationApplications.AsNoTracking().SingleAsync(x => x.StudentId == fixture.Student.Id);
        Assert.Equal($"api/campus-registrations/applications/{item.Id}", created.Location);
        var payload = JsonSerializer.SerializeToElement(created.Value);
        Assert.Equal(item.Id, payload.GetProperty("Id").GetGuid());
        Assert.Equal((int)expected, payload.GetProperty("Status").GetInt32());
        Assert.Equal(own.Id, item.ProjectId);
        Assert.Equal(expected, item.Status);
        Assert.Equal("note", item.ApplicantNote);
        var orders = await db.CampusPaymentOrders.Where(x => x.ApplicationId == item.Id).ToListAsync();
        if (expected == CampusRegistrationApplicationStatus.Confirmed)
            Assert.Equal(CampusPaymentOrderStatus.Paid, Assert.Single(orders).Status);
        else
            Assert.Empty(orders);
    }

    [Fact]
    public async Task CampusReview_ConcurrentUpdateKeepsMessageEnvelopeAndRollsBackOrder()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var scope = new ManagerDataScope();
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "campus-reviewer", DisplayName = "Reviewer" });
        var item = new CampusRegistrationApplication
        {
            Project = new CampusRegistrationProject
            {
                Code = "STALE", Name = "Registration", Capacity = 1, RequiresReview = true, CreatedByUserId = scope.Current.UserId
            },
            StudentId = fixture.Student.Id, Status = CampusRegistrationApplicationStatus.PendingReview
        };
        db.Add(item);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER stale_registration BEFORE UPDATE ON CampusRegistrationApplications
            BEGIN SELECT RAISE(IGNORE); END;
            """);

        var controller = new CampusRegistrationsController(db, scope);
        var result = await controller.Review(item.Id, new(true, "approve"), CancellationToken.None);
        var body = JsonSerializer.SerializeToElement(Assert.IsType<ConflictObjectResult>(result).Value);
        Assert.Equal(Jiaowu.Api.Infrastructure.Localization.SharedResourceText.Get("CampusRegistrations.Messages.RegistrationAlreadyHandled"),
            body.GetProperty("message").GetString());
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.False(await db.CampusPaymentOrders.AnyAsync());
        Assert.False(await db.ApprovalReviewEvents.AnyAsync());
        Assert.Equal(CampusRegistrationApplicationStatus.PendingReview, (await db.CampusRegistrationApplications.SingleAsync()).Status);
    }

    [Theory]
    [InlineData(true, 0, CampusRegistrationApplicationStatus.Confirmed)]
    [InlineData(true, 20, CampusRegistrationApplicationStatus.PendingPayment)]
    [InlineData(false, 20, CampusRegistrationApplicationStatus.Rejected)]
    public async Task CampusReview_StoresDecisionAndCreatesOrderOnlyOnce(bool approved, int fee, CampusRegistrationApplicationStatus expected)
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var scope = new ManagerDataScope();
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "registration-reviewer", DisplayName = "Reviewer" });
        var project = new CampusRegistrationProject
        {
            Code = "REG", Name = "Registration", CollegeId = fixture.CurrentCourse.CollegeId, Capacity = 1,
            RequiresReview = true, FeeAmount = fee, CreatedByUserId = scope.Current.UserId
        };
        var item = new CampusRegistrationApplication
        {
            Project = project, StudentId = fixture.Student.Id, Status = CampusRegistrationApplicationStatus.PendingReview
        };
        db.CampusRegistrationApplications.Add(item);
        await db.SaveChangesAsync();
        var request = new ReviewRequest(approved, "  decision  ");
        var outside = new CampusRegistrationsController(db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<ForbidResult>(await outside.Review(item.Id, request, CancellationToken.None));
        var controller = new CampusRegistrationsController(db, scope);
        Assert.IsType<NoContentResult>(await controller.Review(item.Id, request, CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await controller.Review(item.Id, request, CancellationToken.None));
        var stored = await db.CampusRegistrationApplications.SingleAsync(x => x.Id == item.Id);
        Assert.Equal(expected, stored.Status);
        var decision = await db.ApprovalReviewEvents.SingleAsync(x => x.ApprovalId == item.Id);
        Assert.Equal("CampusRegistration", decision.Type);
        Assert.Equal("decision", decision.Comment);
        Assert.Equal(approved, decision.Approved);
        Assert.Equal(stored.ReviewedAt, decision.ReviewedAt);
        var orders = await db.CampusPaymentOrders.Where(x => x.ApplicationId == item.Id).ToListAsync();
        if (approved)
            Assert.Equal(fee == 0 ? CampusPaymentOrderStatus.Paid : CampusPaymentOrderStatus.Pending, Assert.Single(orders).Status);
        else
            Assert.Empty(orders);
    }

    [Fact]
    public async Task TeacherCourse_ResubmissionAndAssignmentReuseTheApplicationAndPreserveReviewHistory()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var owner = new ApplicationUser { Id = Guid.NewGuid(), UserName = "course-owner", DisplayName = "Teacher" };
        var manager = new CollegeDataScope(fixture.CurrentCourse.CollegeId);
        var teacher = new Teacher
        {
            UserId = owner.Id, TeacherNumber = "T-COURSE", Name = owner.DisplayName, CollegeId = fixture.CurrentCourse.CollegeId
        };
        db.AddRange(owner, teacher,
            new ApplicationUser { Id = manager.Current.UserId, UserName = "course-manager", DisplayName = "Manager" });
        await db.SaveChangesAsync();

        var mine = new TeacherCourseApplicationsController(db, new TeacherDataScope(owner.Id));
        var review = new TeacherCourseApplicationsController(db, manager);
        var request = new TeacherCourseApplicationRequest(fixture.CurrentTerm.Id, fixture.CurrentCourse.Id, "  first  ");
        var ct = CancellationToken.None;
        var created = Assert.IsType<CreatedResult>(await mine.Submit(request, ct));
        var item = await db.TeacherCourseApplications.AsNoTracking().SingleAsync();
        Assert.Equal(string.Empty, created.Location);
        Assert.Equal(item.Id, JsonSerializer.SerializeToElement(created.Value).GetProperty("Id").GetGuid());
        Assert.Equal("first", item.Statement);
        Assert.IsType<ConflictObjectResult>(await mine.Submit(request, ct));
        Assert.IsType<NoContentResult>(await mine.Withdraw(item.Id, ct));
        Assert.IsType<CreatedResult>(await mine.Submit(request, ct));
        Assert.IsType<NoContentResult>(await review.Review(item.Id, new(TeacherCourseApplicationStatus.Rejected, "revise"), ct));
        Assert.IsType<CreatedResult>(await mine.Submit(request with { Statement = "revised" }, ct));
        var pending = await db.TeacherCourseApplications.AsNoTracking().SingleAsync();
        Assert.Equal(item.Id, pending.Id);
        Assert.Equal("revised", pending.Statement);
        Assert.Null(pending.ReviewComment);
        Assert.Null(pending.ReviewedAt);
        Assert.Null(pending.ReviewedByUserId);

        var assignment = new TeacherCourseAssignmentRequest(request.AcademicTermId, teacher.Id, request.CourseId, " assigned ");
        var outside = new TeacherCourseApplicationsController(db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<ValidationProblemDetails>(Assert.IsAssignableFrom<ObjectResult>(await outside.Assign(assignment, ct)).Value);
        var assigned = Assert.IsType<OkObjectResult>(await review.Assign(assignment, ct));
        Assert.Equal(item.Id, JsonSerializer.SerializeToElement(assigned.Value).GetProperty("Id").GetGuid());
        Assert.IsType<ConflictObjectResult>(await review.Assign(assignment, ct));
        Assert.IsType<ConflictObjectResult>(await mine.Withdraw(item.Id, ct));
        var stored = await db.TeacherCourseApplications.AsNoTracking().SingleAsync();
        Assert.Equal(TeacherCourseApplicationStatus.Approved, stored.Status);
        var events = await db.ApprovalReviewEvents.Where(x => x.ApprovalId == item.Id).ToListAsync();
        Assert.Equal(2, events.Count);
        Assert.Contains(events, x => !x.Approved && x.Comment == "revise");
        Assert.Contains(events, x => x.Approved && x.Comment == "assigned");
    }

    [Fact]
    public async Task TeacherCourseReview_RechecksScopeAndPendingStateAndRecordsOnlyOneDecision()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var db = fixture.Db;
        var teacher = new Teacher { TeacherNumber = "REV01", Name = "Reviewer test", CollegeId = fixture.CurrentCourse.CollegeId };
        var item = new TeacherCourseApplication
        {
            TeacherId = teacher.Id, CourseId = fixture.CurrentCourse.Id, AcademicTermId = fixture.CurrentTerm.Id,
            Status = TeacherCourseApplicationStatus.Pending
        };
        var scope = new ManagerDataScope();
        db.Users.Add(new ApplicationUser { Id = scope.Current.UserId, UserName = "course-reviewer", DisplayName = "Reviewer" });
        db.AddRange(teacher, item);
        await db.SaveChangesAsync();
        var request = new TeacherCourseReviewRequest(TeacherCourseApplicationStatus.Rejected, "  reason  ");
        var outside = new TeacherCourseApplicationsController(db, new CollegeDataScope(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(await outside.Review(item.Id, request, CancellationToken.None));

        var controller = new TeacherCourseApplicationsController(db, scope);
        var query = db.TeacherCourseApplications.Where(x => x.Id == item.Id);
        var stale = await query.SingleAsync();
        await query.ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, TeacherCourseApplicationStatus.Withdrawn));
        Assert.Equal(TeacherCourseApplicationStatus.Pending, stale.Status);
        Assert.IsType<ConflictObjectResult>(await controller.Review(item.Id, request, CancellationToken.None));
        Assert.False(await db.ApprovalReviewEvents.AnyAsync(x => x.ApprovalId == item.Id));

        await query.ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, TeacherCourseApplicationStatus.Pending));
        Assert.IsType<NoContentResult>(await controller.Review(item.Id, request, CancellationToken.None));
        Assert.IsType<ConflictObjectResult>(await controller.Review(item.Id, request, CancellationToken.None));
        var stored = await query.AsNoTracking().SingleAsync();
        var decision = await db.ApprovalReviewEvents.SingleAsync(x => x.ApprovalId == item.Id);
        Assert.Equal(TeacherCourseApplicationStatus.Rejected, stored.Status);
        Assert.Equal("TeacherCourseApplication", decision.Type);
        Assert.False(decision.Approved);
        Assert.Equal("reason", decision.Comment);
        Assert.Equal(stored.ReviewComment, decision.Comment);
        Assert.Equal(scope.Current.UserId, decision.ReviewerUserId);
        Assert.Equal(stored.ReviewedAt, decision.ReviewedAt);
    }

    [Fact]
    public async Task Pending_course_applications_follow_teacher_college_scope()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var otherCollege = new College { Code = "OTHER", Name = "其他学院" };
        var ownTeacher = new Teacher { TeacherNumber = "T1", Name = "本院教师", CollegeId = fixture.CurrentCourse.CollegeId };
        var otherTeacher = new Teacher { TeacherNumber = "T2", Name = "外院教师", CollegeId = otherCollege.Id };
        fixture.Db.AddRange(otherCollege, ownTeacher, otherTeacher,
            new TeacherCourseApplication { TeacherId = ownTeacher.Id, CourseId = fixture.CurrentCourse.Id, AcademicTermId = fixture.CurrentTerm.Id },
            new TeacherCourseApplication { TeacherId = otherTeacher.Id, CourseId = fixture.SubstituteCourse.Id, AcademicTermId = fixture.CurrentTerm.Id });
        await fixture.Db.SaveChangesAsync();

        var controller = new ApprovalsController(fixture.Db, new CollegeDataScope(fixture.CurrentCourse.CollegeId));
        var result = await controller.GetPending(1, 20, CancellationToken.None);
        var page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        var item = Assert.Single(page.Items);
        Assert.Equal("TeacherCourseApplication", item.Type);
        Assert.Contains("本院教师", item.Title);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task Pending_returns_a_single_server_page_with_total()
    {
        var commands = new List<string>();
        await using var fixture = await ApprovalFixture.CreateAsync(commands.Add);
        fixture.Db.AddRange(
            new DeferredExam
            {
                StudentId = fixture.Student.Id,
                TeachingTaskId = fixture.CurrentTask.Id,
                Reason = "较早提交",
                SubmittedAt = DateTime.UtcNow.AddMinutes(-2)
            },
            new CourseExemption
            {
                StudentId = fixture.Student.Id,
                TeachingTaskId = fixture.CurrentTask.Id,
                Reason = "较晚提交",
                SubmittedAt = DateTime.UtcNow.AddMinutes(-1)
            });
        await fixture.Db.SaveChangesAsync();

        var controller = new ApprovalsController(
            fixture.Db,
            new ManagerDataScope());
        var result = await controller.GetPending(2, 1, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var page = Assert.IsType<ApprovalPendingResult>(ok.Value);
        Assert.Equal(2, page.Total);
        Assert.Equal(1, page.Counts["CourseExemption"]);
        Assert.Equal(1, page.Counts["DeferredExam"]);
        Assert.Equal(2, page.Page);
        var item = Assert.Single(page.Items);
        Assert.Equal("较早提交", item.Desc);

        var oldest = await controller.GetPending(1, 1, CancellationToken.None, oldestFirst: true);
        var oldestPage = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(oldest.Result).Value);
        Assert.Equal("较早提交", Assert.Single(oldestPage.Items).Desc);
        Assert.Equal(2, oldestPage.Total);

        commands.Clear();
        var filtered = await controller.GetPending(1, 1, CancellationToken.None, type: "CourseExemption");
        var filteredPage = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(filtered.Result).Value);
        Assert.Equal(1, filteredPage.Total);
        Assert.Equal("CourseExemption", Assert.Single(filteredPage.Items).Type);
        Assert.Equal(1, filteredPage.Counts["DeferredExam"]);
        var deferredQuery = Assert.Single(commands, sql => sql.Contains("FROM \"DeferredExams\""));
        Assert.Contains("SELECT COUNT(*)", deferredQuery);

        commands.Clear();
        var empty = await controller.GetPending(1, 1, CancellationToken.None, type: "StudentLeave");
        var emptyPage = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(empty.Result).Value);
        Assert.Empty(emptyPage.Items);
        Assert.Equal(0, emptyPage.Total);
        var leaveQuery = Assert.Single(commands, sql => sql.Contains("FROM \"StudentLeaves\""));
        Assert.Contains("SELECT COUNT(*)", leaveQuery);
    }

    [Fact]
    public async Task Pending_includes_leave_and_discipline_only_for_authorized_scope_and_stage()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        fixture.Db.StudentLeaves.Add(new StudentLeave { StudentId = fixture.Student.Id, Type = StudentLeaveType.Sick, StartAt = DateTime.UtcNow, EndAt = DateTime.UtcNow.AddDays(1), Reason = "病假" });
        fixture.Db.StudentDisciplines.Add(new StudentDiscipline { StudentId = fixture.Student.Id, DisciplineType = "警告", Facts = "事实", Basis = "依据", DecisionNumber = "1", DecisionAuthority = "学院", DecisionDate = DateOnly.FromDateTime(DateTime.Today), EffectiveDate = DateOnly.FromDateTime(DateTime.Today), CreatedByUserId = Guid.NewGuid(), State = StudentDisciplineState.Submitted, SubmittedAt = DateTime.UtcNow });
        await fixture.Db.SaveChangesAsync();

        var manager = new ApprovalsController(fixture.Db, new ManagerDataScope());
        var result = await manager.GetPending(1, 20, CancellationToken.None);
        var page = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(1, page.Counts["StudentLeave"]);
        Assert.Equal("college", Assert.Single(page.Items, x => x.Type == "StudentDiscipline").Stage);

        var outsider = new ApprovalsController(fixture.Db, new CollegeDataScope(Guid.NewGuid()));
        var otherResult = await outsider.GetPending(1, 20, CancellationToken.None);
        var otherPage = Assert.IsType<ApprovalPendingResult>(Assert.IsType<OkObjectResult>(otherResult.Result).Value);
        Assert.DoesNotContain(otherPage.Items, x => x.Type is "StudentLeave" or "StudentDiscipline");
    }

    [Fact]
    public async Task MyCourses_IncludesPublishedScheduledTaskAfterCurrentTermChanges()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        fixture.CurrentTerm.IsCurrent = false;
        fixture.Db.AcademicTerms.Add(new AcademicTerm
        {
            Code = "2026-2",
            Name = "2026—2027 学年第二学期",
            AcademicYear = "2026-2027",
            Season = TermSeason.Spring,
            StartDate = new DateOnly(2027, 2, 20),
            EndDate = new DateOnly(2027, 7, 1),
            IsCurrent = true
        });
        fixture.Db.SchedulePlans.Add(new SchedulePlan
        {
            AcademicTermId = fixture.CurrentTerm.Id,
            Name = "正式课表",
            Version = "v1",
            Status = SchedulePlanStatus.Published,
            Entries =
            [
                new ScheduleEntry
                {
                    TeachingTaskId = fixture.CurrentTask.Id,
                    DayOfWeek = 1,
                    StartPeriod = 1,
                    PeriodCount = 2,
                    StartWeek = 1,
                    EndWeek = 16,
                    WeekPattern = WeekPattern.All
                }
            ]
        });
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Controller.GetMyEnrolledCourses(
            CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var options = Assert.IsAssignableFrom<
            IEnumerable<StudentApprovalCourseOption>>(ok.Value).ToList();
        var option = Assert.Single(options);
        Assert.Equal(fixture.CurrentTask.Id, option.TeachingTaskId);
        Assert.Equal(fixture.CurrentCourse.Id, option.CourseId);
        Assert.True(option.HasPublishedSchedule);
    }

    [Fact]
    public async Task Exemption_RejectsTeachingTaskOutsideStudentsCurrentCourses()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var unrelatedTask = new TeachingTask
        {
            TaskNumber = "2026-1-OTHER-01",
            Name = "其他教学班",
            AcademicTermId = fixture.CurrentTerm.Id,
            CourseId = fixture.SubstituteCourse.Id,
            Capacity = 30,
            Status = TeachingTaskStatus.Published
        };
        fixture.Db.TeachingTasks.Add(unrelatedTask);
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Controller.ApplyExemption(
            new ExemptionRequest(unrelatedTask.Id, "申请原因"),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Empty(fixture.Db.CourseExemptions);
    }

    [Fact]
    public async Task Substitution_AcceptsCurrentCourseAndPublishedPassedCourse()
    {
        await using var fixture = await ApprovalFixture.CreateAsync();
        var historicalTerm = new AcademicTerm
        {
            Code = "2025-2",
            Name = "2025—2026 学年第二学期",
            AcademicYear = "2025-2026",
            Season = TermSeason.Spring,
            StartDate = new DateOnly(2026, 2, 20),
            EndDate = new DateOnly(2026, 7, 1)
        };
        var historicalTask = new TeachingTask
        {
            TaskNumber = "2025-2-PASS-01",
            Name = "已通过课程教学班",
            AcademicTermId = historicalTerm.Id,
            CourseId = fixture.SubstituteCourse.Id,
            Capacity = 30,
            Status = TeachingTaskStatus.Closed
        };
        var sheet = new GradeSheet
        {
            TeachingTaskId = historicalTask.Id,
            Status = GradeSheetStatus.Published,
            PublishedAt = DateTime.UtcNow.AddDays(-30),
            Records =
            [
                new GradeRecord
                {
                    StudentId = fixture.Student.Id,
                    TotalScore = 86,
                    GradePoint = 3.6m
                }
            ]
        };
        fixture.Db.AddRange(historicalTerm, historicalTask, sheet,
            new CourseEquivalencyRule
            {
                OriginalCourseId = fixture.CurrentCourse.Id,
                SubstituteCourseId = fixture.SubstituteCourse.Id,
                IsEnabled = true,
                Notes = "测试等价规则"
            });
        await fixture.Db.SaveChangesAsync();

        var result = await fixture.Controller.ApplySubstitution(
            new SubstitutionRequest(
                fixture.CurrentCourse.Id,
                fixture.SubstituteCourse.Id,
                "课程内容相近"),
            CancellationToken.None);

        Assert.IsType<CreatedResult>(result);
        var substitution = Assert.Single(fixture.Db.CourseSubstitutions);
        Assert.Equal(fixture.CurrentCourse.Id, substitution.OriginalCourseId);
        Assert.Equal(
            fixture.SubstituteCourse.Id,
            substitution.SubstituteCourseId);

        var curriculum = new StudentCurriculumController(fixture.Db, new StudentDataScope(fixture.Student.UserId!.Value));
        var unlinked = new StudentCurriculumController(fixture.Db, new StudentDataScope(Guid.NewGuid()));
        Assert.IsType<ConflictObjectResult>(await unlinked.GetMine(default));

        async Task<JsonElement> ReadPlan()
        {
            var response = Assert.IsType<OkObjectResult>(await curriculum.GetMine(default));
            return JsonSerializer.SerializeToElement(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                .GetProperty("plan");
        }

        Assert.Equal(JsonValueKind.Null, (await ReadPlan()).ValueKind);
        var cohort = await fixture.Db.AdministrativeClasses.SingleAsync(x => x.Id == fixture.Student.AdministrativeClassId);
        fixture.Db.CurriculumPlans.Add(new CurriculumPlan
        {
            MajorId = cohort.MajorId,
            EffectiveGrade = cohort.Grade,
            Name = "方案",
            Version = "1",
            Status = CurriculumPlanStatus.Published,
            Modules = [new CurriculumModule
            {
                Code = "M",
                Name = "模块",
                Courses = [new CurriculumCourse { CourseId = fixture.CurrentCourse.Id, RecommendedSemester = 1 }]
            }]
        });
        await fixture.Db.SaveChangesAsync();
        Assert.Equal(0, (await ReadPlan()).GetProperty("summary").GetProperty("completedCourseCount").GetInt32());

        substitution.Status = ApprovalStatus.Approved;
        await fixture.Db.SaveChangesAsync();
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US", "zh-CN" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                var plan = await ReadPlan();
                Assert.Equal(1, plan.GetProperty("summary").GetProperty("completedCourseCount").GetInt32());
                var latest = plan.GetProperty("modules")[0].GetProperty("courses")[0].GetProperty("latestResult");
                Assert.Equal(language == "en-US" ? "Course substitution" : "课程替代", latest.GetProperty("termName").GetString());
                Assert.Equal(language == "en-US" ? "Course equivalency rule" : "等价课程规则", latest.GetProperty("taskNumber").GetString());
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    private sealed class ApprovalFixture : IAsyncDisposable
    {
        private ApprovalFixture(
            SqliteConnection connection,
            AppDbContext db,
            Student student,
            AcademicTerm currentTerm,
            Course currentCourse,
            Course substituteCourse,
            TeachingTask currentTask,
            ApprovalsController controller)
        {
            Connection = connection;
            Db = db;
            Student = student;
            CurrentTerm = currentTerm;
            CurrentCourse = currentCourse;
            SubstituteCourse = substituteCourse;
            CurrentTask = currentTask;
            Controller = controller;
        }

        private SqliteConnection Connection { get; }
        public AppDbContext Db { get; }
        public Student Student { get; }
        public AcademicTerm CurrentTerm { get; }
        public Course CurrentCourse { get; }
        public Course SubstituteCourse { get; }
        public TeachingTask CurrentTask { get; }
        public ApprovalsController Controller { get; }

        public static async Task<ApprovalFixture> CreateAsync(Action<string>? recordCommand = null, CommitFailureInterceptor? commitFailure = null)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection);
            if (recordCommand != null) options.LogTo(recordCommand, [RelationalEventId.CommandExecuted]);
            if (commitFailure != null)
                options.AddInterceptors(commitFailure).ReplaceService<IExecutionStrategyFactory, CommitRetryStrategyFactory>();
            var db = new AppDbContext(options.Options);
            await db.Database.EnsureCreatedAsync();

            var college = new College { Code = "CS", Name = "计算机学院" };
            var major = new Major
            {
                Code = "080901",
                Name = "计算机科学与技术",
                CollegeId = college.Id,
                DegreeType = "工学学士"
            };
            var administrativeClass = new AdministrativeClass
            {
                Code = "CS2026-01",
                Name = "计科 2026-1 班",
                MajorId = major.Id,
                Grade = 2026
            };
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "202601001",
                NormalizedUserName = "202601001",
                DisplayName = "测试学生"
            };
            var student = new Student
            {
                StudentNumber = "202601001",
                Name = "测试学生",
                UserId = user.Id,
                AdministrativeClassId = administrativeClass.Id,
                EnrollmentYear = 2026,
                EnrollmentDate = new DateOnly(2026, 9, 1)
            };
            var currentTerm = new AcademicTerm
            {
                Code = "2026-1",
                Name = "2026—2027 学年第一学期",
                AcademicYear = "2026-2027",
                Season = TermSeason.Autumn,
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = new DateOnly(2027, 1, 20),
                IsCurrent = true
            };
            var currentCourse = CreateCourse(college.Id, "CS101", "程序设计基础");
            var substituteCourse = CreateCourse(college.Id, "CS102", "程序设计进阶");
            var currentTask = new TeachingTask
            {
                TaskNumber = "2026-1-CS101-01",
                Name = "程序设计基础教学班",
                AcademicTermId = currentTerm.Id,
                CourseId = currentCourse.Id,
                Capacity = 60,
                Status = TeachingTaskStatus.Published,
                Classes =
                [
                    new TeachingTaskClass
                    {
                        AdministrativeClassId = administrativeClass.Id
                    }
                ]
            };
            db.AddRange(
                college,
                major,
                administrativeClass,
                user,
                student,
                currentTerm,
                currentCourse,
                substituteCourse,
                currentTask);
            await db.SaveChangesAsync();

            var controller = new ApprovalsController(
                db,
                new StudentDataScope(user.Id));
            return new ApprovalFixture(
                connection,
                db,
                student,
                currentTerm,
                currentCourse,
                substituteCourse,
                currentTask,
                controller);
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await Connection.DisposeAsync();
        }

        private static Course CreateCourse(
            Guid collegeId,
            string code,
            string name) =>
            new()
            {
                Code = code,
                Name = name,
                CollegeId = collegeId,
                Credits = 3,
                TotalHours = 48,
                LectureHours = 32,
                PracticeHours = 16,
                Nature = CourseNature.MajorRequired,
                AssessmentMethod = AssessmentMethod.Examination
            };
    }

    private sealed class StudentDataScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId,
            "测试学生",
            null,
            DataScope.Self,
            new HashSet<string>([SystemRoles.Student]));
    }

    private sealed class SpecialistDataScope(Guid userId, Guid? collegeId, string[] roles) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(userId, "专项管理员", collegeId,
            EffectiveDataScopeResolver.Resolve(roles), new HashSet<string>(roles));
    }

    private sealed class ManagerDataScope : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(),
            "测试管理员",
            null,
            DataScope.All,
            new HashSet<string>([SystemRoles.SuperAdmin]));
    }

    private sealed class MissingCollegeDataScope : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(Guid.NewGuid(), "学院管理员", null, DataScope.College, new HashSet<string>([SystemRoles.CollegeAdmin]));
    }

    private sealed class CollegeDataScope(Guid collegeId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            Guid.NewGuid(), "学院管理员", collegeId, DataScope.College,
            new HashSet<string>([SystemRoles.CollegeAdmin]));
    }

    private sealed class CounselorDataScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId, "辅导员", null, DataScope.Class,
            new HashSet<string>([SystemRoles.Counselor]));
    }

    private sealed class TeacherDataScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId, "教师", null, DataScope.Self,
            new HashSet<string>([SystemRoles.Teacher]));
    }

    private sealed class DualRoleDataScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(
            userId, "多角色用户", Guid.NewGuid(), DataScope.College,
            new HashSet<string>([SystemRoles.CollegeAdmin, SystemRoles.Student, SystemRoles.Teacher]));
    }
}
