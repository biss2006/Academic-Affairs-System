using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class MakeupEnrollmentCommands(
    AppDbContext db, MakeupExamEligibilityService eligibilityService, IStringLocalizer<SharedResource>? localizer)
{
    public Task<ExamResult> EnrollStudentsAsync(
        Guid id,
        EnrollStudentsRequest request,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            var session = await db.MakeupExamSessions
                .Include(x => x.MakeupExamPlan)
                .Include(x => x.Enrollments)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (session is null) return ExamResult.Missing();
            if (session.MakeupExamPlan!.Status != MakeupExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Enrollment.PublishedCannotEdit"));

            var eligible = await eligibilityService.GetEligibleStudentsAsync(
                session.TeachingTaskId, cancellationToken);
            var byStudent = eligible.ToDictionary(e => e.StudentId);

            var alreadyEnrolled = session.Enrollments.Select(e => e.StudentId).ToHashSet();
            var validIds = request.StudentIds
                .Where(sid => !alreadyEnrolled.Contains(sid))
                .Distinct()
                .ToList();

            if (validIds.Count == 0)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Enrollment.NoValidStudents"));

            var invalidIds = validIds.Where(sid => !byStudent.ContainsKey(sid)).ToList();
            if (invalidIds.Count > 0)
                return ExamResult.Conflict(SharedResourceText.Get(localizer, "MakeupExams.Enrollment.IneligibleCount", invalidIds.Count));

            // Check for time conflicts with other makeup sessions
            var conflictIds = await db.MakeupExamEnrollments.AsNoTracking()
                .Where(x => x.MakeupExamSession!.StartsAt < session.EndsAt &&
                            session.StartsAt < x.MakeupExamSession.EndsAt)
                .WhereIn(validIds, x => x.StudentId)
                .Select(x => x.StudentId)
                .Distinct()
                .ToListAsync(cancellationToken);

            if (conflictIds.Count > 0)
            {
                var conflictNumbers = await db.Students
                    .WhereIn(conflictIds, s => s.Id)
                    .Select(s => s.StudentNumber)
                    .ToListAsync(cancellationToken);
                return ExamResult.Conflict(SharedResourceText.Get(
                    localizer,
                    "MakeupExams.Enrollment.ExistingMakeupExams",
                    string.Join(", ", conflictNumbers)));
            }

            foreach (var studentId in validIds)
            {
                var info = byStudent[studentId];
                session.Enrollments.Add(new MakeupExamEnrollment
                {
                    MakeupExamSessionId = id,
                    StudentId = studentId,
                    Reason = info.Reason,
                    SourceGradeRecordId = info.SourceGradeRecordId,
                    SourceDeferredExamId = info.SourceDeferredExamId
                });
            }

            return ExamResult.Updated();
        }, cancellationToken);

    public Task<ExamResult> RemoveEnrollmentAsync(
        Guid id,
        Guid studentId,
        CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            var enrollment = await db.MakeupExamEnrollments
                .Include(x => x.MakeupExamSession)
                    .ThenInclude(x => x!.MakeupExamPlan)
                .FirstOrDefaultAsync(x => x.MakeupExamSessionId == id &&
                                          x.StudentId == studentId, cancellationToken);
            if (enrollment is null) return ExamResult.Missing();
            if (enrollment.MakeupExamSession!.MakeupExamPlan!.Status != MakeupExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Enrollment.PublishedCannotEdit"));
            db.MakeupExamEnrollments.Remove(enrollment);
            return ExamResult.Updated();
        }, cancellationToken);
}
