using Jiaowu.Api.Modules.Approvals.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class ApplicationCommands(AppDbContext db, ICurrentUserDataScope scope, Func<Guid, IDormitoryReviewWriter> reviewWriter)
{
    private readonly DormitoryAccess access = new(db, scope);

    public async Task<DormitoryResult> CreateApplication(CreateDormitoryApplicationRequest request, CancellationToken ct)
    {
        var studentId = await access.CurrentStudentId(ct);
        if (studentId is null) return new Blocked(SharedResourceText.Get("DormitoryServices.StudentProfile.NotLinked"));
        var occupancy = await db.DormitoryOccupancies.AsNoTracking().FirstOrDefaultAsync(x => x.StudentId == studentId, ct);
        if (occupancy is null) return new Blocked(SharedResourceText.Get("DormitoryServices.Application.NoCurrentOccupancy"));
        if (!Enum.IsDefined(request.Type)) return new Invalid(SharedResourceText.Get("DormitoryServices.Application.TypeInvalid"));
        var reason = Normalize(request.Reason);
        if (reason is null || reason.Length > 1000) return new Invalid(SharedResourceText.Get("DormitoryServices.Application.ReasonRequired"));
        if (await db.DormitoryApplications.AnyAsync(x => x.StudentId == studentId &&
            (x.Status == DormitoryApplicationStatus.Submitted || x.Status == DormitoryApplicationStatus.CounselorApproved), ct))
            return new Blocked(SharedResourceText.Get("DormitoryServices.Application.AlreadyPending"));
        var application = new DormitoryApplication
        {
            StudentId = studentId.Value,
            Type = request.Type,
            CurrentBedId = occupancy.DormitoryBedId,
            PreferredBuildingId = request.Type == DormitoryApplicationType.Transfer ? request.PreferredBuildingId : null,
            PreferredRoomId = request.Type == DormitoryApplicationType.Transfer ? request.PreferredRoomId : null,
            Reason = reason
        };
        db.Add(application);
        await db.SaveChangesAsync(ct);
        return new Data(new { application.Id });
    }

    private Task<DormitoryResult> TransitionApplicationAsync(Func<Task<DormitoryResult>> transition, CancellationToken ct) =>
        db.ExecuteInRetriableTransactionAsync<DormitoryResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var result = await transition();
            if (result is Saved)
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            return result;
        }, ct, System.Data.IsolationLevel.Serializable);

    public Task<DormitoryResult> CounselorReview(Guid id, DormitoryReviewRequest request, CancellationToken ct) =>
        TransitionApplicationAsync(async () =>
        {
            var application = await access.ApplyApplicationScope(db.DormitoryApplications).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (application is null) return new Missing();
            if (application.Status != DormitoryApplicationStatus.Submitted) return new Blocked(SharedResourceText.Get("DormitoryServices.Application.NotAtCounselorReview"));
            reviewWriter(scope.Current.UserId).Record(application, request.Approved, request.Comment);
            return new Saved();
        }, ct);

    public Task<DormitoryResult> FinalReview(Guid id, DormitoryFinalReviewRequest request, CancellationToken ct) =>
        TransitionApplicationAsync(async () =>
        {
            var application = await db.DormitoryApplications.Include(x => x.Student).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (application is null) return new Missing();
            if (application.Status != DormitoryApplicationStatus.CounselorApproved) return new Blocked(SharedResourceText.Get("DormitoryServices.Application.CounselorApprovalRequired"));
            var writer = reviewWriter(scope.Current.UserId);
            if (!request.Approved)
            {
                writer.Record(application, false, request.Comment);
                return new Saved();
            }
            var occupancy = await db.DormitoryOccupancies.FirstOrDefaultAsync(x => x.StudentId == application.StudentId, ct);
            if (occupancy is null || (application.CurrentBedId.HasValue && occupancy.DormitoryBedId != application.CurrentBedId))
                return new Blocked(SharedResourceText.Get("DormitoryServices.Application.OccupancyChanged"));
            var fromBedId = occupancy.DormitoryBedId;
            Guid? toBedId = null;
            if (application.Type == DormitoryApplicationType.Transfer)
            {
                if (!request.TargetBedId.HasValue) return new Invalid(SharedResourceText.Get("DormitoryServices.Application.TargetBedRequired"));
                var target = await db.DormitoryBeds.Include(x => x.Occupancy).Include(x => x.DormitoryRoom)!.ThenInclude(x => x!.DormitoryBuilding)
                    .FirstOrDefaultAsync(x => x.Id == request.TargetBedId, ct);
                if (target is null || target.Occupancy != null || !target.IsEnabled) return new Blocked(SharedResourceText.Get("DormitoryServices.Application.TargetBedUnavailable"));
                if (!GenderAllowed(application.Student!.Gender, target.DormitoryRoom!) ||
                    !GenderCompatible(application.Student.Gender, await access.CurrentRoomGenders(target.DormitoryRoomId, ct, application.StudentId)))
                    return new Invalid(SharedResourceText.Get("DormitoryServices.Room.GenderMismatch"));
                occupancy.DormitoryBedId = target.Id; occupancy.CheckInDate = DateOnly.FromDateTime(DateTime.Today); toBedId = target.Id;
                application.TargetBedId = target.Id;
            }
            else db.Remove(occupancy);
            writer.Record(application, true, request.Comment);
            db.Add(new DormitoryStayHistory
            {
                StudentId = application.StudentId,
                FromBedId = fromBedId,
                ToBedId = toBedId,
                Action = application.Type == DormitoryApplicationType.Transfer ? DormitoryStayAction.Transfer : DormitoryStayAction.Checkout,
                EffectiveDate = DateOnly.FromDateTime(DateTime.Today),
                Reason = application.Reason,
                DormitoryApplicationId = application.Id,
                OperatedByUserId = scope.Current.UserId
            });
            return new Saved();
        }, ct);

    public Task<DormitoryResult> CancelApplication(Guid id, CancellationToken ct) =>
        TransitionApplicationAsync(async () =>
        {
            var studentId = await access.CurrentStudentId(ct);
            var application = await db.DormitoryApplications.FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, ct);
            if (application is null) return new Missing();
            if (application.Status != DormitoryApplicationStatus.Submitted) return new Blocked(SharedResourceText.Get("DormitoryServices.Application.CannotWithdraw"));
            application.Status = DormitoryApplicationStatus.Cancelled;
            return new Saved();
        }, ct);
}
