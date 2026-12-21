using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed class ScheduleSettingsCommands(AppDbContext db, IAppCache cache)
{
    public Task<ScheduleResult> SaveOptimizationSettingsAsync(
        Guid academicTermId,
        ScheduleOptimizationSettingsRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db,
            () => SaveOptimizationSettingsCoreAsync(academicTermId, request, cancellationToken), cancellationToken, "ScheduleSettings.Messages.OperationConflict");

    private async Task<ScheduleResult> SaveOptimizationSettingsCoreAsync(
        Guid academicTermId,
        ScheduleOptimizationSettingsRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == academicTermId && x.IsEnabled,
                cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("AcademicCalendar.Term.Unavailable"));

        var settings = await db.ScheduleOptimizationSettings
            .FirstOrDefaultAsync(x => x.AcademicTermId == academicTermId, cancellationToken);
        if (settings is null)
        {
            settings = ScheduleOptimizationSettings.CreateDefault(academicTermId);
            db.ScheduleOptimizationSettings.Add(settings);
        }
        settings.TeacherSameDayWeight = request.TeacherSameDayWeight;
        settings.ClassSameDayWeight = request.ClassSameDayWeight;
        settings.ClassGapWeight = request.ClassGapWeight;
        settings.ConsecutiveClassWeight = request.ConsecutiveClassWeight;
        settings.EarlyPeriodPenalty = request.EarlyPeriodPenalty;
        settings.LatePeriodPenalty = request.LatePeriodPenalty;
        settings.RoomCapacityWasteWeight = request.RoomCapacityWasteWeight;
        settings.CoursePreferenceWeight = request.CoursePreferenceWeight;
        settings.TeacherGapWeight = request.TeacherGapWeight;
        settings.DailyOverloadWeight = request.DailyOverloadWeight;
        settings.CrossCampusTransferWeight = request.CrossCampusTransferWeight;
        settings.LongBreakWeight = request.LongBreakWeight;
        settings.DailyPeriodTarget = request.DailyPeriodTarget ?? settings.DailyPeriodTarget;
        settings.ClassConsecutivePeriodTarget = request.ClassConsecutivePeriodTarget ?? settings.ClassConsecutivePeriodTarget;
        settings.CrossCampusTransferMinutes = request.CrossCampusTransferMinutes ?? settings.CrossCampusTransferMinutes;
        settings.LongBreakMinutes = request.LongBreakMinutes ?? settings.LongBreakMinutes;
        settings.GeneticPopulationSize = request.GeneticPopulationSize;
        settings.GeneticGenerationCount = request.GeneticGenerationCount;
        settings.GeneticMutationRatePercent = request.GeneticMutationRatePercent;
        return ScheduleResult.Updated(ScheduleSettingsResponse.From(settings));
    }

    public async Task<ScheduleResult> ReplaceTimeSlotsAsync(
        Guid academicTermId,
        IReadOnlyList<ScheduleTimeSlotRequest> requests,
        CancellationToken cancellationToken)
    {
        var result = await ScheduleTransaction.ExecuteAsync(db,
            () => ReplaceTimeSlotsCoreAsync(academicTermId, requests, cancellationToken), cancellationToken, "ScheduleSettings.Messages.OperationConflict");
        if (result.Status == ScheduleStatus.Updated)
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, cancellationToken);
        return result;
    }

    private async Task<ScheduleResult> ReplaceTimeSlotsCoreAsync(
        Guid academicTermId,
        IReadOnlyList<ScheduleTimeSlotRequest> requests,
        CancellationToken cancellationToken)
    {
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == academicTermId && x.IsEnabled,
                cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("AcademicCalendar.Term.Unavailable"));
        if (requests.Count == 0)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.PeriodRequired"));
        if (requests.Select(x => x.PeriodNumber).Distinct().Count() != requests.Count)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.DuplicatePeriodNumber"));
        if (requests.Any(x => x.StartsAt >= x.EndsAt))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.PeriodStartMustPrecedeEnd"));
        var ordered = requests.OrderBy(x => x.StartsAt).ToList();
        if (ordered.Zip(ordered.Skip(1)).Any(pair => pair.First.EndsAt > pair.Second.StartsAt))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.OverlappingPeriods"));

        var existing = await db.ScheduleTimeSlots
            .Where(x => x.AcademicTermId == academicTermId)
            .ToListAsync(cancellationToken);
        db.ScheduleTimeSlots.RemoveRange(existing);
        db.ScheduleTimeSlots.AddRange(requests.Select(request => new ScheduleTimeSlot
        {
            AcademicTermId = academicTermId,
            PeriodNumber = request.PeriodNumber,
            Name = request.Name.Trim(),
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            IsEnabled = request.IsEnabled
        }));
        return ScheduleResult.Updated();
    }

    public Task<ScheduleResult> SaveConstraintAsync(
        Guid teachingTaskId,
        TeachingTaskScheduleConstraintRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db,
            () => SaveConstraintCoreAsync(teachingTaskId, request, cancellationToken), cancellationToken, "ScheduleSettings.Messages.OperationConflict");

    private async Task<ScheduleResult> SaveConstraintCoreAsync(
        Guid teachingTaskId,
        TeachingTaskScheduleConstraintRequest request,
        CancellationToken cancellationToken)
    {
        if (request.AllowedDayOfWeeks.Any(day => day is < 1 or > 7))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidAllowedDays"));
        if (request.EarliestPeriod.HasValue &&
            request.LatestPeriod.HasValue &&
            request.EarliestPeriod > request.LatestPeriod)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidPeriodRange"));
        if (request.PreferredDayOfWeeks?.Any(day => day is < 1 or > 7) == true)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidPreferredDays"));
        if (request.PreferredEarliestPeriod.HasValue &&
            request.PreferredLatestPeriod.HasValue &&
            request.PreferredEarliestPeriod > request.PreferredLatestPeriod)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidPreferredPeriodRange"));
        if (!Enum.IsDefined(request.SchedulingMode))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.InvalidDeliveryMode"));
        var task = await db.TeachingTasks
            .FirstOrDefaultAsync(x => x.Id == teachingTaskId, cancellationToken);
        if (task is null) return ScheduleResult.Missing();
        if (request.SchedulingMode == TeachingTaskSchedulingMode.Flexible &&
            await HasScheduleEntriesAsync([teachingTaskId], cancellationToken))
            return ScheduleResult.Conflict(SharedResourceText.Get("ScheduleSettings.Messages.RemoveScheduledEntriesBeforeChangingMode"));

        task.SchedulingMode = request.SchedulingMode;
        if (request.SchedulingMode == TeachingTaskSchedulingMode.Flexible)
        {
            var flexibleConstraint = await db.TeachingTaskScheduleConstraints
                .Include(x => x.AllowedClassrooms)
                .Include(x => x.AllowedExperimentClassrooms)
                .FirstOrDefaultAsync(x => x.TeachingTaskId == teachingTaskId, cancellationToken);
            if (flexibleConstraint is not null)
            {
                ClearConstraint(flexibleConstraint);
            }
            return ScheduleResult.Updated();
        }

        Building? building = null;
        if (request.RequiredBuildingId.HasValue)
        {
            building = await db.Buildings.AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == request.RequiredBuildingId && x.IsEnabled,
                    cancellationToken);
            if (building is null) return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.BuildingUnavailable"));
            if (request.RequiredCampusId.HasValue &&
                building.CampusId != request.RequiredCampusId)
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.BuildingOutsideCampus"));
        }
        if (request.RequiredCampusId.HasValue &&
            !await db.Campuses.AnyAsync(
                x => x.Id == request.RequiredCampusId && x.IsEnabled,
                cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.CampusUnavailable"));

        Building? experimentBuilding = null;
        if (request.ExperimentRequiredBuildingId.HasValue)
        {
            experimentBuilding = await db.Buildings.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == request.ExperimentRequiredBuildingId && x.IsEnabled,
                    cancellationToken);
            if (experimentBuilding is null) return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabBuildingUnavailable"));
            if (request.ExperimentRequiredCampusId.HasValue &&
                experimentBuilding.CampusId != request.ExperimentRequiredCampusId)
                return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabBuildingOutsideCampus"));
        }
        if (request.ExperimentRequiredCampusId.HasValue &&
            !await db.Campuses.AnyAsync(x => x.Id == request.ExperimentRequiredCampusId && x.IsEnabled,
                cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabCampusUnavailable"));

        var allowedRooms = await db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled)
            .WhereIn(request.AllowedClassroomIds, x => x.Id)
            .Include(x => x.Building)
            .ToListAsync(cancellationToken);
        if (allowedRooms.Count != request.AllowedClassroomIds.Distinct().Count())
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.RoomUnavailable"));
        if (building is not null && allowedRooms.Any(x => x.BuildingId != building.Id))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.RoomOutsideBuilding"));
        if (request.RequiredCampusId.HasValue &&
            allowedRooms.Any(x => x.Building!.CampusId != request.RequiredCampusId))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.RoomOutsideCampus"));

        var allowedExperimentRoomIds = request.AllowedExperimentClassroomIds?.Distinct().ToArray() ?? [];
        var allowedExperimentRooms = await db.Classrooms.AsNoTracking()
            .Where(x => x.IsEnabled)
            .WhereIn(allowedExperimentRoomIds, x => x.Id)
            .Include(x => x.Building)
            .ToListAsync(cancellationToken);
        if (allowedExperimentRooms.Count != allowedExperimentRoomIds.Length)
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabUnavailable"));
        if (experimentBuilding is not null && allowedExperimentRooms.Any(x => x.BuildingId != experimentBuilding.Id))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabOutsideBuilding"));
        if (request.ExperimentRequiredCampusId.HasValue &&
            allowedExperimentRooms.Any(x => x.Building!.CampusId != request.ExperimentRequiredCampusId))
            return ScheduleResult.Invalid(SharedResourceText.Get("ScheduleSettings.Messages.LabOutsideCampus"));

        var constraint = await db.TeachingTaskScheduleConstraints
            .Include(x => x.AllowedClassrooms)
            .Include(x => x.AllowedExperimentClassrooms)
            .FirstOrDefaultAsync(x => x.TeachingTaskId == teachingTaskId, cancellationToken);
        if (constraint is null)
        {
            constraint = new TeachingTaskScheduleConstraint { TeachingTaskId = teachingTaskId };
            db.TeachingTaskScheduleConstraints.Add(constraint);
        }
        constraint.RequiresClassroom = request.RequiresClassroom;
        constraint.RequiredCampusId = request.RequiresClassroom
            ? request.RequiredCampusId
            : null;
        constraint.RequiredBuildingId = request.RequiresClassroom
            ? request.RequiredBuildingId
            : null;
        constraint.ExperimentRequiredCampusId = request.RequiresClassroom
            ? request.ExperimentRequiredCampusId
            : null;
        constraint.ExperimentRequiredBuildingId = request.RequiresClassroom
            ? request.ExperimentRequiredBuildingId
            : null;
        constraint.AllowedDayOfWeeks = request.AllowedDayOfWeeks.Count == 0
            ? null
            : string.Join(',', request.AllowedDayOfWeeks.Distinct().Order());
        constraint.EarliestPeriod = request.EarliestPeriod;
        constraint.LatestPeriod = request.LatestPeriod;
        constraint.PreferredDayOfWeeks = request.PreferredDayOfWeeks?.Count > 0
            ? string.Join(',', request.PreferredDayOfWeeks.Distinct().Order())
            : null;
        constraint.PreferredEarliestPeriod = request.PreferredEarliestPeriod;
        constraint.PreferredLatestPeriod = request.PreferredLatestPeriod;
        constraint.AllowedExperimentVenueNatures = request.AllowedExperimentVenueNatures;
        db.TeachingTaskAllowedClassrooms.RemoveRange(constraint.AllowedClassrooms);
        db.TeachingTaskAllowedExperimentClassrooms.RemoveRange(constraint.AllowedExperimentClassrooms);
        constraint.AllowedClassrooms = request.RequiresClassroom
            ? request.AllowedClassroomIds.Distinct().Select(classroomId =>
                new TeachingTaskAllowedClassroom { ClassroomId = classroomId }).ToList()
            : [];
        constraint.AllowedExperimentClassrooms = request.RequiresClassroom
            ? allowedExperimentRoomIds.Select(classroomId =>
                new TeachingTaskAllowedExperimentClassroom { ClassroomId = classroomId }).ToList()
            : [];
        return ScheduleResult.Updated();
    }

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

    private Task<bool> HasScheduleEntriesAsync(
        IReadOnlyCollection<Guid> taskIds,
        CancellationToken cancellationToken) =>
        db.ScheduleEntries.AsNoTracking()
            .WhereIn(taskIds, x => x.TeachingTaskId)
            .AnyAsync(cancellationToken);

    private void ClearConstraint(TeachingTaskScheduleConstraint constraint)
    {
        constraint.RequiresClassroom = false;
        constraint.RequiredCampusId = null;
        constraint.RequiredBuildingId = null;
        constraint.ExperimentRequiredCampusId = null;
        constraint.ExperimentRequiredBuildingId = null;
        constraint.AllowedDayOfWeeks = null;
        constraint.EarliestPeriod = null;
        constraint.LatestPeriod = null;
        constraint.PreferredDayOfWeeks = null;
        constraint.PreferredEarliestPeriod = null;
        constraint.PreferredLatestPeriod = null;
        db.TeachingTaskAllowedClassrooms.RemoveRange(constraint.AllowedClassrooms);
        db.TeachingTaskAllowedExperimentClassrooms.RemoveRange(constraint.AllowedExperimentClassrooms);
        constraint.AllowedClassrooms = [];
        constraint.AllowedExperimentClassrooms = [];
    }
}
