using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Dormitories.Contracts;

public sealed record DormitoryBuildingRequest(string Code, string Name, Guid? CampusId, int FloorCount,
    DormitoryGenderPolicy GenderPolicy, bool IsEnabled, string? Notes);
public sealed record DormitoryRoomRequest(Guid BuildingId, string RoomNumber, int Floor, DormitoryGenderPolicy GenderPolicy,
    int BedCount, bool IsEnabled, string? Notes);
public sealed record ReplaceDormitoryBedsRequest(IReadOnlyList<string> BedNumbers);
public sealed record DormitoryAllocationPreviewRequest(IReadOnlyList<Guid> StudentIds, IReadOnlyList<Guid> BuildingIds);
public sealed record DormitoryAllocationJobPayload(Guid[] StudentIds, Guid[] BuildingIds);
public sealed record DormitoryAllocationSuggestion(Guid StudentId, string StudentNumber, string StudentName,
    string MajorName, string ClassName, Guid BedId, string BuildingName, string RoomNumber, string BedNumber, int MatchScore);
public sealed record AllocationPreviewResult(IReadOnlyList<DormitoryAllocationSuggestion> Assignments, IReadOnlyList<object> Unassigned, string? Error);
public sealed record DormitoryAllocationItem(Guid StudentId, Guid BedId);
public sealed record CommitDormitoryAllocationRequest(string? Name, DormitoryAllocationMode Mode, DateOnly CheckInDate,
    string? Reason, IReadOnlyList<DormitoryAllocationItem> Assignments, Guid? JobId = null);
public sealed record DormitoryTransferRequest(Guid TargetBedId, DateOnly TransferDate, string? Reason);
public sealed record UpdateDormitoryCheckInDateRequest(DateOnly CheckInDate);
public sealed record CreateDormitoryApplicationRequest(DormitoryApplicationType Type, Guid? PreferredBuildingId,
    Guid? PreferredRoomId, string Reason);
public sealed record DormitoryReviewRequest(bool Approved, string? Comment);
public sealed record DormitoryFinalReviewRequest(bool Approved, Guid? TargetBedId, string? Comment);
