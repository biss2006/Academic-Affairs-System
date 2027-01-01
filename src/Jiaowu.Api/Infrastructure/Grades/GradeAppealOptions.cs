namespace Jiaowu.Api.Infrastructure.Grades;

public sealed class GradeAppealOptions
{
    public const string SectionName = "GradeAppeals";
    public int WindowDays { get; set; } = 14;
}
