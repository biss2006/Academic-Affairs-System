using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Contracts;

public sealed record ClassroomReservationTimeSlotDto(
    int PeriodNumber,
    string Name,
    string StartTime,
    string EndTime);

public sealed record ClassroomReservationDto(
    Guid Id,
    Guid ApplicantUserId,
    string ApplicantName,
    Guid ApplicantCollegeId,
    string ApplicantCollegeName,
    Guid AcademicTermId,
    string AcademicTermName,
    Guid ClassroomId,
    string ClassroomCode,
    string ClassroomName,
    string BuildingName,
    string CampusName,
    DateOnly ReservationDate,
    int StartPeriod,
    int PeriodCount,
    int AttendeeCount,
    string Purpose,
    string ContactPhone,
    string? Notes,
    ClassroomReservationStatus Status,
    string? ReviewComment,
    DateTime? ReviewedAt,
    DateTime? CancelledAt,
    DateTime CreatedAt);
