namespace Jiaowu.Api.Modules.Timetables.Contracts;

public sealed record FreeClassroomTimeSlotDto(
    int PeriodNumber,
    string Name,
    string StartTime,
    string EndTime);
