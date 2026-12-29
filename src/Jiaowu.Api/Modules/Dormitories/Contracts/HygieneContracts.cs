using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Dormitories.Contracts;

public sealed record CreateDormitoryHygieneBatchRequest(string Name, DateOnly InspectionDate, string? Inspector);
public sealed record DormitoryHygieneScoreRequest(Guid DormitoryRoomId, decimal FloorScore, decimal BeddingScore,
    decimal BelongingsScore, decimal FacilitiesScore, decimal SafetyScore, string? Issues, string? Notes,
    bool IsViolation = false);
public sealed record UpsertDormitoryHygieneScoresRequest(IReadOnlyList<DormitoryHygieneScoreRequest> Scores);
public sealed record CreateDormitoryHygieneCalculationRequest(Guid AcademicTermId, IReadOnlyList<Guid> BatchIds);
