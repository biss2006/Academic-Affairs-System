using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed partial class ScheduleSettingsCommands
{
    public Task<ScheduleResult> SaveConstraintsBatchAsync(
        TeachingTaskScheduleConstraintBatchRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db,
            () => SaveConstraintsBatchCoreAsync(request, cancellationToken), cancellationToken, "ScheduleSettings.Messages.OperationConflict");

    private async Task<ScheduleResult> SaveConstraintsBatchCoreAsync(
        TeachingTaskScheduleConstraintBatchRequest request,
        CancellationToken cancellationToken)
    {
        var taskIds = request.TeachingTaskIds.Distinct().ToArray();
        if (taskIds.Length == 0)
            return ScheduleResult.Invalid(SharedResourceText.Get("Experiments.Task.Required"));
        if (request.AllowedDayOfWeeks?.Any(day => day is < 1 or > 7) == true)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidAllowedDays"));
        if (request.EarliestPeriod.HasValue &&
            request.LatestPeriod.HasValue &&
            request.EarliestPeriod > request.LatestPeriod)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidPeriodRange"));
        if (request.SchedulingMode.HasValue &&
            !Enum.IsDefined(request.SchedulingMode.Value))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidDeliveryMode"));
        if (!request.SchedulingMode.HasValue &&
             !request.RequiresClassroom.HasValue &&
             request.AllowedDayOfWeeks is null &&
             !request.UpdateClassroomScope &&
             !request.UpdateExperimentClassroomScope &&
             !request.AllowedExperimentVenueNatures.HasValue &&
             !request.UpdatePeriodRange &&
            !request.EarliestPeriod.HasValue &&
            !request.LatestPeriod.HasValue)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.BatchFieldRequired"));
        if (request.UpdateClassroomScope && request.RequiresClassroom == false)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.RoomRequirementsConflict"));
        if (request.UpdateExperimentClassroomScope && request.RequiresClassroom == false)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabRequirementsConflict"));

        var tasks = await db.TeachingTasks
            .Where(x =>
                x.AcademicTermId == request.AcademicTermId &&
                x.Status == TeachingTaskStatus.Published)
            .WhereIn(taskIds, x => x.Id)
            .Include(x => x.Course)
            .ToListAsync(cancellationToken);
        if (tasks.Count != taskIds.Length)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.TasksUnavailable"));
        if (request.SchedulingMode == TeachingTaskSchedulingMode.Flexible &&
            await HasScheduleEntriesAsync(taskIds, cancellationToken))
            return ScheduleResult.Conflict(SharedResourceText.Get("ScheduleSettings.Messages.BatchContainsScheduledTasks"));
        if (request.UpdateClassroomScope && tasks.Any(task =>
                (request.SchedulingMode ?? task.SchedulingMode) ==
                TeachingTaskSchedulingMode.Flexible))
            return ScheduleResult.Conflict(SharedResourceText.Get("ScheduleSettings.Messages.UnscheduledCannotAssignRoom"));
        if (request.UpdateExperimentClassroomScope && tasks.Any(task =>
                (request.SchedulingMode ?? task.SchedulingMode) ==
                TeachingTaskSchedulingMode.Flexible))
            return ScheduleResult.Conflict(SharedResourceText.Get("ScheduleSettings.Messages.UnscheduledCannotAssignLab"));

        Building? building = null;
        List<Classroom> allowedRooms = [];
        var experimentRoomIds = request.AllowedExperimentClassroomIds?.Distinct().ToArray() ?? [];
        Building? experimentBuilding = null;
        List<Classroom> allowedExperimentRooms = [];
        if (request.UpdateClassroomScope)
        {
            if (request.RequiredBuildingId.HasValue)
            {
                building = await db.Buildings.AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.Id == request.RequiredBuildingId && x.IsEnabled,
                        cancellationToken);
                if (building is null)
                    return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.BuildingUnavailable"));
                if (request.RequiredCampusId.HasValue &&
                    building.CampusId != request.RequiredCampusId)
                    return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.BuildingOutsideCampus"));
            }
            if (request.RequiredCampusId.HasValue &&
                !await db.Campuses.AnyAsync(
                    x => x.Id == request.RequiredCampusId && x.IsEnabled,
                    cancellationToken))
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.CampusUnavailable"));

            var roomIds = request.AllowedClassroomIds?.Distinct().ToArray() ?? [];
            allowedRooms = await db.Classrooms.AsNoTracking()
                .Where(x => x.IsEnabled)
                .WhereIn(roomIds, x => x.Id)
                .Include(x => x.Building)
                .ToListAsync(cancellationToken);
            if (allowedRooms.Count != roomIds.Length)
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.RoomUnavailable"));
            if (building is not null &&
                allowedRooms.Any(x => x.BuildingId != building.Id))
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.RoomOutsideBuilding"));
            if (request.RequiredCampusId.HasValue &&
                allowedRooms.Any(x =>
                    x.Building!.CampusId != request.RequiredCampusId))
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.RoomOutsideCampus"));
        }
        if (request.UpdateExperimentClassroomScope)
        {
            if (request.ExperimentRequiredBuildingId.HasValue)
            {
                experimentBuilding = await db.Buildings.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == request.ExperimentRequiredBuildingId && x.IsEnabled,
                        cancellationToken);
                if (experimentBuilding is null)
                    return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabBuildingUnavailable"));
                if (request.ExperimentRequiredCampusId.HasValue &&
                    experimentBuilding.CampusId != request.ExperimentRequiredCampusId)
                    return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabBuildingOutsideLabCampus"));
            }
            if (request.ExperimentRequiredCampusId.HasValue &&
                !await db.Campuses.AnyAsync(x => x.Id == request.ExperimentRequiredCampusId && x.IsEnabled,
                    cancellationToken))
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabCampusUnavailable"));
            allowedExperimentRooms = await db.Classrooms.AsNoTracking()
                .Where(x => x.IsEnabled)
                .WhereIn(experimentRoomIds, x => x.Id)
                .Include(x => x.Building)
                .ToListAsync(cancellationToken);
            if (allowedExperimentRooms.Count != experimentRoomIds.Length)
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabUnavailable"));
            if (experimentBuilding is not null &&
                allowedExperimentRooms.Any(x => x.BuildingId != experimentBuilding.Id))
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabOutsideBuilding"));
            if (request.ExperimentRequiredCampusId.HasValue &&
                allowedExperimentRooms.Any(x => x.Building!.CampusId != request.ExperimentRequiredCampusId))
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabOutsideCampus"));
        }

        var constraints = await db.TeachingTaskScheduleConstraints
           .WhereIn(taskIds, x => x.TeachingTaskId)
            .Include(x => x.AllowedClassrooms)
            .Include(x => x.AllowedExperimentClassrooms)
            .ToDictionaryAsync(x => x.TeachingTaskId, cancellationToken);
        foreach (var task in tasks)
        {
            if (request.SchedulingMode.HasValue)
                task.SchedulingMode = request.SchedulingMode.Value;
            if (task.SchedulingMode == TeachingTaskSchedulingMode.Flexible)
            {
                if (constraints.TryGetValue(task.Id, out var flexibleConstraint))
                    ClearConstraint(flexibleConstraint);
                continue;
            }

            if (!constraints.TryGetValue(task.Id, out var constraint))
            {
                var changesConstraint =
                    request.RequiresClassroom.HasValue ||
                    request.AllowedDayOfWeeks is not null ||
                    request.UpdateClassroomScope ||
                    request.UpdateExperimentClassroomScope ||
                    request.AllowedExperimentVenueNatures.HasValue ||
                    request.UpdatePeriodRange;
                if (!changesConstraint) continue;
                constraint = new TeachingTaskScheduleConstraint { TeachingTaskId = task.Id };
                constraints[task.Id] = constraint;
                db.TeachingTaskScheduleConstraints.Add(constraint);
            }

            if (request.RequiresClassroom.HasValue)
            {
                constraint.RequiresClassroom = request.RequiresClassroom.Value;
                if (!request.RequiresClassroom.Value)
                {
                    constraint.RequiredCampusId = null;
                    constraint.RequiredBuildingId = null;
                    db.TeachingTaskAllowedClassrooms.RemoveRange(constraint.AllowedClassrooms);
                    db.TeachingTaskAllowedExperimentClassrooms.RemoveRange(
                        constraint.AllowedExperimentClassrooms);
                    constraint.AllowedClassrooms = [];
                    constraint.AllowedExperimentClassrooms = [];
                }
            }
            if (request.AllowedDayOfWeeks is not null)
            {
                constraint.AllowedDayOfWeeks = request.AllowedDayOfWeeks.Count == 0
                    ? null
                    : string.Join(',', request.AllowedDayOfWeeks.Distinct().Order());
            }
            if (request.UpdateClassroomScope)
            {
                constraint.RequiresClassroom = true;
                constraint.RequiredCampusId = request.RequiredCampusId;
                constraint.RequiredBuildingId = request.RequiredBuildingId;
                db.TeachingTaskAllowedClassrooms.RemoveRange(
                    constraint.AllowedClassrooms);
                constraint.AllowedClassrooms = allowedRooms.Select(room =>
                    new TeachingTaskAllowedClassroom
                    {
                        ClassroomId = room.Id
                    }).ToList();
            }
            if (task.Course?.PracticeHours > 0 && request.AllowedExperimentVenueNatures.HasValue)
                constraint.AllowedExperimentVenueNatures = request.AllowedExperimentVenueNatures.Value;
            if (task.Course?.PracticeHours > 0 && request.UpdateExperimentClassroomScope)
            {
                constraint.ExperimentRequiredCampusId = request.ExperimentRequiredCampusId;
                constraint.ExperimentRequiredBuildingId = request.ExperimentRequiredBuildingId;
                db.TeachingTaskAllowedExperimentClassrooms.RemoveRange(
                    constraint.AllowedExperimentClassrooms);
                constraint.AllowedExperimentClassrooms = allowedExperimentRooms.Select(room =>
                    new TeachingTaskAllowedExperimentClassroom { ClassroomId = room.Id }).ToList();
            }
            if (request.UpdatePeriodRange)
            {
                constraint.EarliestPeriod = request.EarliestPeriod;
                constraint.LatestPeriod = request.LatestPeriod;
            }
        }

        return ScheduleResult.Updated(new { AffectedCount = tasks.Count });
    }
}
