using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Graduation.Contracts;

public sealed record AcademicPlanningRequest(
    IReadOnlyCollection<AcademicPlanningTermRequest> Terms);

public sealed record AcademicPlanningTermRequest(
    [Range(1, 30)] int Semester,
    IReadOnlyCollection<Guid> CourseIds);
