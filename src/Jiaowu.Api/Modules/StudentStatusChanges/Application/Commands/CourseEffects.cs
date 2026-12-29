using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Commands;

internal sealed class CourseEffects(AppDbContext db, IStatusReviewEffects effects)
{
    internal async Task ApplyAsync(StudentStatusChange change, IReadOnlyList<CourseImpactItem> impact,
        HashSet<Guid> releasedOfferingIds, Guid actorId, DateTime reviewedAt, CancellationToken token)
    {
        var excludedTaskIds = impact.Where(x => x.Disposition is "Remove" or "RemoveEmptyGrade" or "ArchiveDraftGrade")
            .Select(x => x.TeachingTaskId).ToArray();
        var emptyGradeTaskIds = impact.Where(x => x.Disposition == "RemoveEmptyGrade")
            .Select(x => x.TeachingTaskId).ToArray();
        var emptyGrades = await db.GradeRecords.Where(x => x.StudentId == change.StudentId &&
            emptyGradeTaskIds.Contains(x.GradeSheet!.TeachingTaskId)).ToListAsync(token);
        db.GradeRecords.RemoveRange(emptyGrades);
        var draftGradeTaskIds = impact.Where(x => x.Disposition == "ArchiveDraftGrade")
            .Select(x => x.TeachingTaskId).ToArray();
        var draftGrades = await db.GradeRecords.Include(x => x.GradeSheet)
            .Include(x => x.ItemScores).ThenInclude(x => x.GradeItem)
            .Where(x => x.StudentId == change.StudentId && draftGradeTaskIds.Contains(x.GradeSheet!.TeachingTaskId))
            .ToListAsync(token);
        foreach (var grade in draftGrades)
        {
            var snapshot = new
            {
                grade.RegularScore,
                grade.FinalScore,
                grade.TotalScore,
                grade.GradePoint,
                Result = grade.Result?.ToString(),
                grade.IsPassed,
                ExamStatus = grade.ExamStatus.ToString(),
                grade.Notes,
                Sheet = new
                {
                    grade.GradeSheet!.RegularWeight,
                    grade.GradeSheet.FinalWeight,
                    EvaluationMethod = grade.GradeSheet.EvaluationMethod.ToString(),
                    Status = grade.GradeSheet.Status.ToString()
                },
                Items = grade.ItemScores.Select(x => new
                {
                    x.GradeItemId,
                    Name = x.GradeItem!.Name,
                    x.GradeItem.Weight,
                    x.GradeItem.SortOrder,
                    SourceType = x.GradeItem.SourceType.ToString(),
                    x.Score
                }).ToArray()
            };
            db.StudentStatusChangeGradeArchives.Add(new StudentStatusChangeGradeArchive
            {
                StudentStatusChangeId = change.Id,
                StudentId = change.StudentId,
                TeachingTaskId = grade.GradeSheet!.TeachingTaskId,
                GradeSheetId = grade.GradeSheetId,
                OriginalGradeRecordId = grade.Id,
                ArchivedByUserId = actorId,
                ArchivedAt = reviewedAt,
                SnapshotJson = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            });
        }
        db.GradeRecords.RemoveRange(draftGrades);
        var existingEffects = await db.StudentStatusChangeCourseEffects
            .Where(x => x.StudentId == change.StudentId && excludedTaskIds.Contains(x.TeachingTaskId))
            .Select(x => x.TeachingTaskId).ToListAsync(token);
        foreach (var taskId in excludedTaskIds.Except(existingEffects))
            db.StudentStatusChangeCourseEffects.Add(new StudentStatusChangeCourseEffect
            {
                StudentStatusChangeId = change.Id,
                StudentId = change.StudentId,
                TeachingTaskId = taskId
            });
        var enrollments = await db.CourseEnrollments.Where(x => x.StudentId == change.StudentId &&
            (x.Status == CourseEnrollmentStatus.Enrolled || x.Status == CourseEnrollmentStatus.Waitlisted) &&
            excludedTaskIds.Contains(x.CourseSelectionOffering!.TeachingTaskId)).ToListAsync(token);
        foreach (var enrollment in enrollments)
        {
            if (enrollment.Status == CourseEnrollmentStatus.Waitlisted)
            {
                enrollment.Status = CourseEnrollmentStatus.Cancelled;
                enrollment.WaitlistResolvedAt = reviewedAt;
                enrollment.WaitlistResolutionReason = effects.WaitlistCancellationReason;
            }
            else
            {
                releasedOfferingIds.Add(enrollment.CourseSelectionOfferingId);
                enrollment.Status = CourseEnrollmentStatus.Withdrawn;
                enrollment.WithdrawnAt = reviewedAt;
            }
        }
        // Preserve historical and same-day experiment attendance. Future
        // bookings affected by the change are cancelled and seats released.
        var localToday = DateOnly.FromDateTime(reviewedAt.AddHours(8));
        var bookingTaskIds = change.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Withdrawal
            ? impact.Select(x => x.TeachingTaskId).ToArray() : excludedTaskIds;
        var futureBookings = await db.ExperimentBookings.Include(x => x.ExperimentSession)
            .Where(x => x.StudentId == change.StudentId && x.Status == ExperimentBookingStatus.Booked &&
                x.ExperimentSession!.Status == ExperimentSessionStatus.Scheduled && x.ExperimentSession.SessionDate > localToday &&
                bookingTaskIds.Contains(x.ExperimentProject!.TeachingTaskId))
            .ToListAsync(token);
        var cancelledBookingIds = futureBookings.Select(x => x.Id).ToArray();
        var affectedSessionIds = futureBookings.Select(x => x.ExperimentSessionId).Distinct().ToArray();
        var remainingCounts = await db.ExperimentBookings.AsNoTracking()
            .Where(x => affectedSessionIds.Contains(x.ExperimentSessionId) &&
                x.Status == ExperimentBookingStatus.Booked && !cancelledBookingIds.Contains(x.Id))
            .GroupBy(x => x.ExperimentSessionId).Select(group => new { SessionId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.SessionId, x => x.Count, token);
        foreach (var booking in futureBookings)
        {
            db.StudentStatusChangeExperimentEffects.Add(new StudentStatusChangeExperimentEffect
            {
                StudentStatusChangeId = change.Id,
                ExperimentBookingId = booking.Id,
                ExperimentSessionId = booking.ExperimentSessionId,
                StudentId = booking.StudentId,
                CancelledAt = reviewedAt,
                CancelledByUserId = actorId,
                Reason = "学籍异动终审自动取消"
            });
            booking.Status = ExperimentBookingStatus.Cancelled;
            booking.CancelledAt = reviewedAt;
            booking.ExperimentSession!.ReservedCount = remainingCounts.GetValueOrDefault(booking.ExperimentSessionId);
        }
        if (change.Type is StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
        {
            var start = (await db.AcademicTerms.AsNoTracking().SingleAsync(x => x.Id == change.AffectedTermId, token)).StartDate;
            var oldTargetTasks = await db.TeachingTasks.AsNoTracking().Where(x => x.AcademicTerm!.StartDate < start &&
                x.Classes.Any(c => c.AdministrativeClassId == change.TargetClassId) &&
                !db.GradeRecords.Any(g => g.StudentId == change.StudentId && g.GradeSheet!.TeachingTaskId == x.Id) &&
                !db.StudentStatusChangeCourseEffects.Any(e => e.StudentId == change.StudentId && e.TeachingTaskId == x.Id))
                .Select(x => x.Id).ToListAsync(token);
            foreach (var taskId in oldTargetTasks)
                db.StudentStatusChangeCourseEffects.Add(new StudentStatusChangeCourseEffect
                { StudentStatusChangeId = change.Id, StudentId = change.StudentId, TeachingTaskId = taskId });
            change.Student!.AdministrativeClassId = change.TargetClassId!.Value;
        }
    }
}
