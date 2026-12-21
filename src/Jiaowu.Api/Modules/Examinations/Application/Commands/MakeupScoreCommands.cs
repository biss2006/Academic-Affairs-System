using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Jiaowu.Api.Modules.Grades.Contracts;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class MakeupScoreCommands(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, IMakeupGradePolicy policy)
{
    public Task<ExamResult> RecordScoresAsync(
        Guid id, IReadOnlyList<RecordMakeupScoreRequest> scores, CancellationToken cancellationToken) =>
        ExamTransaction.ExecuteMakeupAsync(db, async () =>
        {
            var user = currentUserDataScope.Current;
            var manager = user.IsInRole(SystemRoles.SuperAdmin) || user.IsInRole(SystemRoles.AcademicAdmin);
            var session = await db.MakeupExamSessions.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new
                {
                    x.TeachingTaskId,
                    x.MakeupExamPlan!.Status,
                    Teaches = x.TeachingTask!.Teachers.Any(t => t.Teacher!.UserId == user.UserId)
                }).SingleOrDefaultAsync(cancellationToken);
            if (session is null) return ExamResult.Missing();
            if (!manager && !(user.IsInRole(SystemRoles.Teacher) && session.Teaches))
                return new ExamResult(ExamStatus.Forbidden);
            if (session.Status != MakeupExamPlanStatus.Published)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Grades.PublishedPlanRequired"));

            var ids = scores.Select(x => x.StudentId).Distinct().ToArray();
            if (ids.Length == 0 || ids.Length != scores.Count ||
                scores.Any(x => x.StudentId == Guid.Empty || x.Score is < 0 or > 100))
                return ExamResult.Invalid(SharedResourceText.Get("Grades.Errors.TheRequestContainsInvalidOrDuplicateGradeRecords"));

            var enrollments = await db.MakeupExamEnrollments
                .Where(x => x.MakeupExamSessionId == id)
                .WhereIn(ids, x => x.StudentId)
                .ToDictionaryAsync(x => x.StudentId, cancellationToken);
            if (enrollments.Count != ids.Length)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Grades.NotEnrolled"));

            // A task has one sheet and a sheet has one record per student. Never follow an
            // enrollment link to a different student or task, even for historical enrollments.
            var records = await db.GradeRecords
                .Where(x => x.GradeSheet!.TeachingTaskId == session.TeachingTaskId)
                .WhereIn(ids, x => x.StudentId)
                .Include(x => x.GradeSheet).ThenInclude(x => x!.Items)
                .Include(x => x.ItemScores)
                .AsSplitQuery()
                .ToDictionaryAsync(x => x.StudentId, cancellationToken);
            if (records.Count != ids.Length)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Grades.SourceGradeSheetRequired"));
            if (ids.Any(studentId => enrollments[studentId].SourceGradeRecordId is Guid source &&
                    source != records[studentId].Id))
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Grades.SourceMismatch"));

            if (records.Values.Any(x => x.ExamStatus == GradeExamStatus.Disqualified) ||
                await db.ExamEligibilityDecisions.AsNoTracking()
                    .Where(x => x.TeachingTaskId == session.TeachingTaskId && x.Cancelled)
                    .WhereIn(ids, x => x.StudentId).AnyAsync(cancellationToken))
                return ExamResult.Conflict(SharedResourceText.Get("Grades.Messages.DisqualifiedGradeManagedByAttendance"));

            foreach (var entry in scores)
            {
                var enrollment = enrollments[entry.StudentId];
                var record = records[entry.StudentId];
                enrollment.SourceGradeRecordId ??= record.Id;
                enrollment.MakeupScore = entry.Score;
                policy.Apply(record, enrollment.Reason, entry.Score);
            }
            return ExamResult.Updated();
        }, cancellationToken);
}
