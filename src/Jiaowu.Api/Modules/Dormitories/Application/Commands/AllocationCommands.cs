using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;
using static Jiaowu.Api.Modules.Dormitories.Domain.DormitoryRules;
using static Jiaowu.Api.Modules.Dormitories.Application.AllocationLimits;

namespace Jiaowu.Api.Modules.Dormitories.Application.Commands;

internal sealed class AllocationCommands(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<DormitoryResult> PreviewAllocation(DormitoryAllocationPreviewRequest request, CancellationToken ct)
    {
        var studentIds = request.StudentIds?.Distinct().ToArray() ?? [];
        var buildingIds = request.BuildingIds ?? [];
        if (studentIds.Length == 0 || studentIds.Length > 2000) return new Invalid(SharedResourceText.Get("DormitoryServices.Allocation.StudentCountRange"));
        var batch = new DormitoryAllocationBatch
        {
            Name = $"宿舍自动分配预览 {DateTime.Now:yyyy-MM-dd HH:mm}",
            Mode = DormitoryAllocationMode.Automatic,
            Status = DormitoryAllocationBatchStatus.Queued,
            RequestedCount = studentIds.Length,
            CreatedByUserId = scope.Current.UserId,
            RequestPayload = JsonSerializer.Serialize(new DormitoryAllocationJobPayload(studentIds, buildingIds.ToArray()))
        };
        db.Add(batch);
        db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(
            BackgroundJobKind.DormitoryAutomaticAllocation, batch.Id));
        await db.SaveChangesAsync(ct);
        return new Queued(new { JobId = batch.Id, batch.Status });
    }

    public async Task<DormitoryResult> CommitAllocation(CommitDormitoryAllocationRequest request, CancellationToken ct)
    {
        if (request.Assignments.Count == 0 || request.Assignments.Count > 2000) return new Invalid(SharedResourceText.Get("DormitoryServices.Allocation.ResultCountRange"));
        if (request.Assignments.Select(x => x.StudentId).Distinct().Count() != request.Assignments.Count ||
            request.Assignments.Select(x => x.BedId).Distinct().Count() != request.Assignments.Count)
            return new Invalid(SharedResourceText.Get("DormitoryServices.Allocation.DuplicateStudentOrBed"));
        var studentIds = request.Assignments.Select(x => x.StudentId).ToArray();
        var bedIds = request.Assignments.Select(x => x.BedId).ToArray();
        var students = new Dictionary<Guid, Student>();
        foreach (var idBatch in studentIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            foreach (var student in await db.Students.AsNoTracking()
                         .WhereIn(idBatch, x => x.Id)
                         .ToListAsync(ct))
                students[student.Id] = student;
        }
        var beds = new Dictionary<Guid, DormitoryBed>();
        foreach (var idBatch in bedIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            foreach (var bed in await db.DormitoryBeds.AsNoTracking()
                         .Include(x => x.Occupancy)
                         .Include(x => x.DormitoryRoom)!.ThenInclude(x => x!.DormitoryBuilding)
                         .WhereIn(idBatch, x => x.Id)
                         .ToListAsync(ct))
                beds[bed.Id] = bed;
        }
        if (students.Count != studentIds.Length || beds.Count != bedIds.Length) return new Invalid(SharedResourceText.Get("DormitoryServices.Allocation.InvalidStudentOrBed"));
        var alreadyOccupied = false;
        foreach (var idBatch in studentIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            if (!await db.DormitoryOccupancies.AsNoTracking().WhereIn(idBatch, x => x.StudentId).AnyAsync(ct))
                continue;
            alreadyOccupied = true;
            break;
        }
        if (alreadyOccupied || beds.Values.Any(x => x.Occupancy != null || !x.IsEnabled || !x.DormitoryRoom!.IsEnabled))
            return new Blocked(SharedResourceText.Get("DormitoryServices.Allocation.OccupancyChanged"));
        var roomGroups = request.Assignments.GroupBy(item => beds[item.BedId].DormitoryRoomId).ToList();
        var roomIds = roomGroups.Select(x => x.Key).ToArray();
        var existingGenderRows = new List<(Guid RoomId, Gender Gender)>();
        foreach (var idBatch in roomIds.Distinct().Chunk(ProviderSafeIdBatchSize))
        {
            var rows = await db.DormitoryOccupancies.AsNoTracking()
                .WhereIn(idBatch, x => x.DormitoryBed!.DormitoryRoomId)
                .Where(x => x.Student!.Gender != Gender.Unknown)
                .Select(x => new { RoomId = x.DormitoryBed!.DormitoryRoomId, x.Student!.Gender })
                .ToListAsync(ct);
            existingGenderRows.AddRange(rows.Select(x => (x.RoomId, x.Gender)));
        }
        var existingGendersByRoom = existingGenderRows.GroupBy(x => x.RoomId)
            .ToDictionary(x => x.Key, x => x.Select(v => v.Gender).Distinct().ToList());
        foreach (var roomGroup in roomGroups)
        {
            var incomingGenders = roomGroup.Select(item => students[item.StudentId].Gender)
                .Where(gender => gender != Gender.Unknown).Distinct().ToList();
            if (incomingGenders.Count > 1) return new Invalid(SharedResourceText.Get("DormitoryServices.Allocation.MixedGenderRoom"));
            var existingGenders = existingGendersByRoom.GetValueOrDefault(roomGroup.Key) ?? [];
            foreach (var item in roomGroup)
            {
                var student = students[item.StudentId];
                var room = beds[item.BedId].DormitoryRoom!;
                if (!GenderAllowed(student.Gender, room) || !GenderCompatible(student.Gender, existingGenders.Concat(incomingGenders)))
                    return new Invalid(SharedResourceText.Get("DormitoryServices.Allocation.GenderMismatch"));
            }
        }
        DormitoryAllocationBatch batch;
        if (request.JobId.HasValue)
        {
            var existingBatch = await db.DormitoryAllocationBatches.FirstOrDefaultAsync(x => x.Id == request.JobId &&
                x.CreatedByUserId == scope.Current.UserId && x.Mode == DormitoryAllocationMode.Automatic, ct);
            if (existingBatch is null) return new Missing();
            batch = existingBatch;
            if (batch.Status != DormitoryAllocationBatchStatus.PreviewReady)
                return new Blocked(SharedResourceText.Get("DormitoryServices.Allocation.JobNotReady"));
            batch.Name = Normalize(request.Name) ?? batch.Name;
            batch.Status = DormitoryAllocationBatchStatus.Committed;
            batch.AssignedCount = request.Assignments.Count;
            batch.CompletedAt = DateTime.UtcNow;
        }
        else
        {
            batch = new DormitoryAllocationBatch
            {
                Name = Normalize(request.Name) ?? $"宿舍分配 {DateTime.Now:yyyy-MM-dd HH:mm}",
                Mode = request.Mode,
                Status = DormitoryAllocationBatchStatus.Committed,
                RequestedCount = request.Assignments.Count,
                AssignedCount = request.Assignments.Count,
                CreatedByUserId = scope.Current.UserId,
                CompletedAt = DateTime.UtcNow
            };
            db.Add(batch);
        }
        foreach (var item in request.Assignments)
        {
            db.Add(new DormitoryOccupancy { StudentId = item.StudentId, DormitoryBedId = item.BedId, CheckInDate = request.CheckInDate });
            db.Add(new DormitoryStayHistory
            {
                StudentId = item.StudentId,
                ToBedId = item.BedId,
                Action = DormitoryStayAction.CheckIn,
                EffectiveDate = request.CheckInDate,
                Reason = Normalize(request.Reason) ?? "批量宿舍分配",
                DormitoryAllocationBatchId = batch.Id,
                OperatedByUserId = scope.Current.UserId
            });
        }
        await db.SaveChangesAsync(ct);
        return new Data(new { batch.Id, batch.AssignedCount });
    }
}
