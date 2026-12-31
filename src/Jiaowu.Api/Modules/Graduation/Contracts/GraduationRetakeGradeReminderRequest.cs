namespace Jiaowu.Api.Modules.Graduation.Contracts;

public sealed record GraduationRetakeGradeReminderRequest(Guid AcademicTermId, DateTimeOffset SendAt);
