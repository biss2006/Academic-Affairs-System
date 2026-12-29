using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using static Jiaowu.Api.Modules.StudentStatusChanges.Application.StatusResult;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Commands;

internal sealed class ExperimentCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly StatusAccess access = new(db, currentUserDataScope);

    public async Task<StatusResult> CancelFollowUpExperiment(Guid id, Guid bookingId, StudentExperimentCancellationRequest request, CancellationToken token)
    {
        var scope = currentUserDataScope.Current;
        if (!(scope.IsInRole(SystemRoles.CollegeAdmin) || scope.IsInRole(SystemRoles.AcademicAdmin) || scope.IsInRole(SystemRoles.SuperAdmin))) return new Denied();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length is < 10 or > 500)
            return new Invalid(SharedResourceText.Get("StudentStatusChanges.Application.CancelReasonLength"));
        return await db.ExecuteInRetriableTransactionAsync<StatusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var change = await access.ScopedChanges().Include(x => x.AffectedTerm).FirstOrDefaultAsync(x => x.Id == id, token);
            if (change is null) return new Missing();
            if (change.State != StudentStatusChangeState.Approved || change.AffectedTerm is null)
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Booking.ChangeNotEffective"));
            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now.AddHours(8));
            var booking = await access.FollowUpBookings(change, today).Include(x => x.ExperimentSession)
                .Include(x => x.ExperimentProject).ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
                .FirstOrDefaultAsync(x => x.Id == bookingId, token);
            if (booking is null) return new Blocked(SharedResourceText.Get("StudentStatusChanges.Booking.Unavailable"));
            if (!scope.CanAccessCollege(booking.ExperimentProject!.TeachingTask!.Course!.CollegeId)) return new Denied();
            if (await db.StudentStatusChangeExperimentEffects.AnyAsync(x => x.StudentStatusChangeId == id && x.ExperimentBookingId == bookingId, token))
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Booking.AlreadyProcessed"));
            booking.Status = ExperimentBookingStatus.Cancelled;
            booking.CancelledAt = now;
            booking.ExperimentSession!.ReservedCount = await db.ExperimentBookings.CountAsync(x =>
                x.ExperimentSessionId == booking.ExperimentSessionId && x.Status == ExperimentBookingStatus.Booked && x.Id != booking.Id, token);
            db.StudentStatusChangeExperimentEffects.Add(new StudentStatusChangeExperimentEffect
            {
                StudentStatusChangeId = id,
                ExperimentBookingId = booking.Id,
                ExperimentSessionId = booking.ExperimentSessionId,
                StudentId = booking.StudentId,
                CancelledAt = now,
                CancelledByUserId = scope.UserId,
                Reason = request.Reason.Trim()
            });
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return new Saved();
        }, token, IsolationLevel.Serializable);
    }
}
