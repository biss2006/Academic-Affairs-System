using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class MoodleCategoryMapping : EntityBase
{
    public Guid CollegeId { get; set; }
    public Guid AcademicTermId { get; set; }
    public int MoodleCategoryId { get; set; }
}
