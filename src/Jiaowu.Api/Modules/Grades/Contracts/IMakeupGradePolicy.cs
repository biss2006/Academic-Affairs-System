using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Grades.Contracts;

internal interface IMakeupGradePolicy
{
    void Apply(GradeRecord record, MakeupReason reason, decimal score);
}
