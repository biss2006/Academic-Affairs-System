using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.CampusServices.Contracts;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;

namespace Jiaowu.Api.Modules.CampusServices.Application.Commands;

internal sealed class TuitionCreditCalculation(AppDbContext db, ClaimsPrincipal user)
{
    public async Task<CampusResult> LockCredits(Guid termId, CancellationToken ct)
    {
        var setting = await db.TuitionTermSettings.SingleOrDefaultAsync(x => x.AcademicTermId == termId, ct);
        if (setting is null) return CampusResult.Invalid(new { message = SharedResourceText.Get("Tuition.Messages.CreditPriceRequired") });
        if (setting.Status is TuitionTermStatus.Closed or TuitionTermStatus.Reconciliation) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.RecalculationUnavailable") });
        if (await db.CourseSelectionRounds.AnyAsync(x => x.AcademicTermId == termId && x.Status != CourseSelectionRoundStatus.Closed, ct)) return CampusResult.Conflict(new { message = SharedResourceText.Get("Tuition.Messages.OpenEnrollmentRounds") });
        // Students take both class-assigned courses and individually selected courses.
        // A selection-only sum omits most of a student's regular course load.
        var classCourses = await (
            from teachingClass in db.TeachingTaskClasses
            join student in db.Students on teachingClass.AdministrativeClassId equals student.AdministrativeClassId
            where teachingClass.TeachingTask!.AcademicTermId == termId &&
                  teachingClass.TeachingTask.Status != TeachingTaskStatus.Draft
            select new
            {
                StudentId = student.Id,
                CourseId = teachingClass.TeachingTask!.CourseId,
                Credits = teachingClass.TeachingTask.Course!.Credits,
                CourseCode = teachingClass.TeachingTask.Course.Code,
                CourseName = teachingClass.TeachingTask.Course.Name,
                Source = "Class"
            })
            .ToListAsync(ct);

        // A course can appear in more than one selection round or teaching task.
        // Charge its credits once per student, even if multiple rows exist.
        var enrolledCourses = await db.CourseEnrollments
            .Where(x => x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTermId == termId && x.Status == CourseEnrollmentStatus.Enrolled)
            .Select(x => new
            {
                x.StudentId,
                CourseId = x.CourseSelectionOffering!.TeachingTask!.CourseId,
                Credits = x.CourseSelectionOffering.TeachingTask.Course!.Credits,
                CourseCode = x.CourseSelectionOffering.TeachingTask.Course.Code,
                CourseName = x.CourseSelectionOffering.TeachingTask.Course.Name,
                Source = "Selection"
            })
            .ToListAsync(ct);

        var coursesByStudent = classCourses.Concat(enrolledCourses)
            .GroupBy(x => new { x.StudentId, x.CourseId })
            .Select(group => new
            {
                group.Key.StudentId,
                Course = new CreditSnapshotCourse(group.First().CourseCode, group.First().CourseName,
                    group.Max(x => x.Credits), group.Select(x => x.Source).Distinct().OrderBy(x => x).ToArray())
            })
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.Select(item => item.Course).OrderBy(course => course.CourseCode).ToArray());
        var bills = await db.TuitionBills.Where(x => x.AcademicTermId == termId).ToDictionaryAsync(x => x.StudentId, ct);
        foreach (var studentId in coursesByStudent.Keys.Where(id => !bills.ContainsKey(id)))
        {
            var bill = new TuitionBill { AcademicTermId = termId, StudentId = studentId };
            db.TuitionBills.Add(bill);
            bills.Add(studentId, bill);
        }
        var calculatedAt = DateTime.UtcNow;
        Guid? calculatedBy = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var operatorId) ? operatorId : null;
        foreach (var bill in bills.Values)
        {
            var courses = coursesByStudent.GetValueOrDefault(bill.StudentId) ?? [];
            bill.CreditCount = courses.Sum(x => x.Credits);
            bill.CreditFee = decimal.Round(bill.CreditCount * setting.CreditUnitPrice, 2, MidpointRounding.AwayFromZero);
            var snapshot = new TuitionCreditSnapshot
            {
                TuitionBillId = bill.Id, CreditCount = bill.CreditCount, CreditFee = bill.CreditFee,
                CreditUnitPrice = setting.CreditUnitPrice, CalculatedAt = calculatedAt,
                CalculatedByUserId = calculatedBy, CoursesJson = JsonSerializer.Serialize(courses)
            };
            bill.CurrentCreditSnapshotId = snapshot.Id;
            db.TuitionCreditSnapshots.Add(snapshot);
        }
        if (setting.Status == TuitionTermStatus.Draft) setting.Status = TuitionTermStatus.CreditsLocked;
        setting.CreditsLockedAt = calculatedAt;
        setting.CreditsLockedByUserId = calculatedBy;
        await db.SaveChangesAsync(ct); return CampusResult.Found(new { locked = coursesByStudent.Count });
    }
}
