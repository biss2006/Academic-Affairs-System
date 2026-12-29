using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.PhysicalFitness.Contracts;

public sealed record CreatePhysicalTestBatchRequest([Required] string Name, [Required] string AcademicYear, DateOnly TestDate);
public sealed record UpsertPhysicalTestRecordsRequest(List<PhysicalTestRecordRequest> Records);
public sealed record PhysicalTestRecordRequest(
    [Required] string StudentNumber,
    PhysicalTestRecordStatus Status,
    int? GradeLevel,
    decimal? HeightCm,
    decimal? WeightKg,
    decimal? VitalCapacityMl,
    decimal? Sprint50MSeconds,
    decimal? SitAndReachCm,
    decimal? StandingLongJumpCm,
    decimal? StrengthCount,
    decimal? EnduranceRunSeconds,
    string? SpecialReason,
    string? Notes);
public sealed record PhysicalTestBatchCursor(DateOnly TestDate, Guid Id);
public sealed record PhysicalTestRecordCursor(string StudentNumber, Guid Id);
