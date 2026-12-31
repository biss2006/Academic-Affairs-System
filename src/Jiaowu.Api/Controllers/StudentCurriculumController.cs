using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.Student)]
[Route("api/student/curriculum-plan")]
public sealed class StudentCurriculumController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private readonly StudentCurriculumQueries queries = new(db, currentUserDataScope);

    [HttpGet]
    public async Task<ActionResult> GetMine(CancellationToken cancellationToken)
    {
        var result = await queries.GetMine(cancellationToken);
        return result.Status switch
        {
            GraduationStatus.Found => Ok(result.Value),
            GraduationStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
            _ => throw new InvalidOperationException()
        };
    }

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("StudentCurriculum.Messages.CurriculumUnavailable"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
