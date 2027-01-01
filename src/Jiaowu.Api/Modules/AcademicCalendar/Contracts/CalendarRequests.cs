using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.AcademicCalendar.Contracts;

public sealed record AcademicCalendarEventRequest(
    Guid AcademicTermId,
    [Required, MaxLength(120)] string Title,
    AcademicCalendarEventKind Kind,
    DateOnly StartsOn,
    DateOnly? EndsOn,
    [Range(0, 90)] int ReminderDays,
    IReadOnlyCollection<string> AudienceRoles,
    [MaxLength(1000)] string? Description,
    bool IsEnabled = true);

public sealed record HolidaySyncRequest(Guid AcademicTermId, int Year);
