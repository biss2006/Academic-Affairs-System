using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Contracts;

public sealed record CreateClassroomReservationRequest(
    Guid AcademicTermId,
    Guid ClassroomId,
    DateOnly ReservationDate,
    [Range(1, 30)] int StartPeriod,
    [Range(1, 6)] int PeriodCount,
    [Range(1, 10000)] int AttendeeCount,
    [Required, StringLength(200)] string Purpose,
    [Required, StringLength(30)] string ContactPhone,
    [StringLength(500)] string? Notes);

public sealed record ReviewClassroomReservationRequest(
    [StringLength(500)] string? Comment);
