using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Academic;

public sealed record ArchiveCheck(string Message, string? Link = null);
public sealed record ArchivePreview(Guid Id, string Name, bool IsArchived,
    DateTime? ArchivedAt, string? ArchiveReason, IReadOnlyList<ArchiveCheck> Blockers,
    IReadOnlyList<ArchiveCheck> Notices);

public sealed class ArchiveService(AppDbContext db, ICurrentUserDataScope user)
{
    public async Task<(IArchivable Entity, ArchivePreview Preview)?> InspectAsync(
        string kind, Guid id, bool restoring, CancellationToken ct)
    {
        var scope = user.Current;
        var school = scope.IsInRole(SystemRoles.SuperAdmin) || scope.IsInRole(SystemRoles.AcademicAdmin);
        if (!school && !scope.IsInRole(SystemRoles.CollegeAdmin)) return null;
        IArchivable? entity = null;
        string name = "";
        var blockers = new List<ArchiveCheck>();
        var notices = new List<ArchiveCheck>();
        switch (kind)
        {
            case "teachers":
                var teacher = await db.Teachers.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (teacher is null || !scope.CanAccessCollege(teacher.CollegeId)) return null;
                entity = teacher; name = teacher.Name;
                if (!restoring && !teacher.IsArchived)
                {
                    if (teacher.Status is not (TeacherStatus.Retired or TeacherStatus.Departed))
                        blockers.Add(new("仅退休或离职教师可归档。", "/teachers"));
                    if (await db.TeachingTasks.AnyAsync(x => x.Status != TeachingTaskStatus.Closed && x.Teachers.Any(t => t.TeacherId == id), ct))
                        blockers.Add(new("仍有未结课教学任务，请先结课或调整任课教师。", "/teaching-tasks"));
                    if (await db.GradeSheets.AnyAsync(x => x.Status != GradeSheetStatus.Published && x.TeachingTask!.Teachers.Any(t => t.TeacherId == id), ct))
                        blockers.Add(new("仍有未发布成绩。", "/grades"));
                }
                notices.Add(new("归档和恢复不会改变任职状态或登录账号状态。"));
                break;
            case "students":
                var student = await db.Students.Include(x => x.AdministrativeClass).ThenInclude(x => x!.Major).FirstOrDefaultAsync(x => x.Id == id, ct);
                if (student is null || !scope.CanAccessCollege(student.AdministrativeClass!.Major!.CollegeId)) return null;
                entity = student; name = student.Name;
                if (!restoring && !student.IsArchived)
                {
                    if (student.Status is not (StudentStatus.Graduated or StudentStatus.Withdrawn))
                        blockers.Add(new("仅毕业或退学学生可归档。", "/students"));
                    if (await db.CourseEnrollments.AnyAsync(x => x.StudentId == id && (x.Status == CourseEnrollmentStatus.Enrolled || x.Status == CourseEnrollmentStatus.Waitlisted) && x.CourseSelectionOffering!.TeachingTask!.Status != TeachingTaskStatus.Closed, ct))
                        blockers.Add(new("仍有未结课选课或候补记录。", "/course-selections"));
                    if (await db.GradeRecords.AnyAsync(x => x.StudentId == id && x.GradeSheet!.Status != GradeSheetStatus.Published, ct))
                        blockers.Add(new("仍有未发布成绩。", "/grades"));
                    if (await db.StudentStatusChanges.AnyAsync(x => x.StudentId == id && (x.State == StudentStatusChangeState.Submitted || x.State == StudentStatusChangeState.CounselorApproved || x.State == StudentStatusChangeState.CollegeApproved), ct))
                        blockers.Add(new("仍有待审批学籍异动。", "/student-status-changes"));
                    if (await db.GraduationClearanceRecords.AnyAsync(x => x.StudentId == id && x.Status == GraduationClearanceRecordStatus.Pending && x.GraduationClearanceItem!.IsRequired, ct))
                        blockers.Add(new("仍有未完成的必办离校事项。", "/graduation-clearance"));
                    if (await db.CourseExemptions.AnyAsync(x => x.StudentId == id && x.Status == ApprovalStatus.Submitted, ct) ||
                        await db.DeferredExams.AnyAsync(x => x.StudentId == id && x.Status == ApprovalStatus.Submitted, ct) ||
                        await db.CourseSubstitutions.AnyAsync(x => x.StudentId == id && x.Status == ApprovalStatus.Submitted, ct) ||
                        await db.GradeModifications.AnyAsync(x => x.GradeRecord!.StudentId == id && (x.Status == GradeModificationStatus.TeacherSubmitted || x.Status == GradeModificationStatus.CollegeApproved), ct))
                        blockers.Add(new("仍有待审批的课程或成绩申请。", "/approvals"));
                }
                notices.Add(new("保留学籍状态、成绩单及毕业审核依据；账号状态单独管理。"));
                break;
            case "courses":
                var course = await db.Courses.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (course is null || !CourseMaintenancePolicy.CanManage(scope, course.CollegeId, course.Nature)) return null;
                entity = course; name = course.Name;
                if (!restoring && !course.IsArchived)
                {
                    if (await db.TeachingTasks.AnyAsync(x => x.CourseId == id && x.Status != TeachingTaskStatus.Closed, ct))
                        blockers.Add(new("仍有草稿或未结课教学任务。", "/teaching-tasks"));
                    if (await db.CurriculumCourses.AnyAsync(x => x.CourseId == id && x.CurriculumModule!.CurriculumPlan!.Status == CurriculumPlanStatus.Published && db.Students.Any(s => s.Status == StudentStatus.Active && s.AdministrativeClass!.Grade == x.CurriculumModule.CurriculumPlan.EffectiveGrade && s.AdministrativeClass.MajorId == x.CurriculumModule.CurriculumPlan.MajorId), ct))
                        blockers.Add(new("在读学生适用的已发布培养方案仍使用该课程。", "/curriculum"));
                }
                notices.Add(new("归档后不可用于新开课；历史教学、成绩及培养方案引用保留，启停状态不变。"));
                break;
            case "grades":
                var sheet = await db.GradeSheets.Include(x => x.TeachingTask).ThenInclude(x => x!.Course).FirstOrDefaultAsync(x => x.Id == id, ct);
                if (sheet is null || !scope.CanAccessCollege(sheet.TeachingTask!.Course!.CollegeId)) return null;
                entity = sheet; name = sheet.TeachingTask!.Name;
                if (!restoring && !sheet.IsArchived)
                {
                    if (sheet.Status != GradeSheetStatus.Published) blockers.Add(new("仅已发布成绩单可归档。", "/grades"));
                    if (await db.GradeModifications.AnyAsync(x => x.GradeRecord!.GradeSheetId == id && (x.Status == GradeModificationStatus.TeacherSubmitted || x.Status == GradeModificationStatus.CollegeApproved), ct))
                        blockers.Add(new("仍有待审批成绩更正。", "/approvals"));
                }
                notices.Add(new("归档不改变已发布状态、绩点或毕业审核结果；补考和成绩更正继续走原有流程。"));
                break;
            case "terms":
                if (!school) return null;
                var term = await db.AcademicTerms.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (term is null) return null;
                entity = term; name = term.Name;
                if (!restoring && !term.IsArchived)
                {
                    if (term.IsCurrent) blockers.Add(new("当前学期不能归档，请先切换当前学期。", "/base-data"));
                    if (await db.CourseSelectionRounds.AnyAsync(x => x.AcademicTermId == id && x.Status == CourseSelectionRoundStatus.Open, ct))
                        blockers.Add(new("仍有开放的选课批次。", "/course-selections"));
                    if (await db.TeachingTasks.AnyAsync(x => x.AcademicTermId == id && x.Status != TeachingTaskStatus.Closed, ct))
                        blockers.Add(new("仍有草稿或未结课教学任务。", "/teaching-tasks"));
                    if (await db.GradeSheets.AnyAsync(x => x.TeachingTask!.AcademicTermId == id && x.Status != GradeSheetStatus.Published, ct))
                        blockers.Add(new("仍有未发布成绩单。", "/grades"));
                    if (await db.TeachingTasks.AnyAsync(x => x.AcademicTermId == id && x.Status == TeachingTaskStatus.Closed && !db.GradeSheets.Any(s => s.TeachingTaskId == x.Id), ct))
                        blockers.Add(new("有已结课教学任务尚未建立成绩单。", "/grades"));
                }
                notices.Add(new("不会批量归档人员或课程，也不会冻结补考和成绩更正；恢复后不会自动成为当前学期。"));
                break;
        }
        return entity is null ? null : (entity, new(id, name, entity.IsArchived, entity.ArchivedAt, entity.ArchiveReason, blockers, notices));
    }

    public Task<ArchiveOperationResult> ChangeAsync(string kind, Guid id, bool archived, string reason, CancellationToken ct) =>
        db.ExecuteInRetriableTransactionAsync<ArchiveOperationResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var item = await InspectAsync(kind, id, !archived, ct);
            if (item is null) return new(id, false, "记录不存在或无权操作。");
            if (item.Value.Preview.Blockers.Count > 0)
                return new(id, false, string.Join("；", item.Value.Preview.Blockers.Select(x => x.Message)));
            if (item.Value.Entity.IsArchived != archived)
            {
                Apply(kind, id, item.Value.Entity, archived, reason);
                await db.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
            return new(id, true, archived ? "已归档" : "已恢复");
        }, ct, IsolationLevel.Serializable);

    public void Apply(string kind, Guid id, IArchivable entity, bool archived, string reason)
    {
        entity.IsArchived = archived;
        entity.ArchivedAt = archived ? DateTime.UtcNow : null;
        entity.ArchivedByUserId = archived ? user.Current.UserId : null;
        entity.ArchiveReason = archived ? reason.Trim() : null;
        db.ArchiveEvents.Add(new ArchiveEvent { Kind = kind, EntityId = id, IsArchived = archived,
            ActorUserId = user.Current.UserId, ActorName = user.Current.DisplayName, Reason = reason.Trim() });
    }
}

public sealed record ArchiveOperationResult(Guid Id, bool Success, string Message);
