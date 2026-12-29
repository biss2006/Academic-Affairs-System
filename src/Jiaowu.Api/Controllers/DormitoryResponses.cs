using Jiaowu.Api.Modules.Dormitories.Application;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

internal static class DormitoryResponses
{
    internal static ActionResult Map(DormitoryResult result) => result switch
    {
        DormitoryResult.Data data => new OkObjectResult(data.Value),
        DormitoryResult.Queued queued => new AcceptedResult((string?)null, queued.Value),
        DormitoryResult.Blocked blocked => new ConflictObjectResult(new ProblemDetails { Status = 409, Detail = blocked.Detail }),
        DormitoryResult.Invalid invalid => BadInput(invalid),
        DormitoryResult.Missing => new NotFoundResult(),
        DormitoryResult.Denied => new ForbidResult(),
        DormitoryResult.Saved => new NoContentResult(),
        _ => throw new InvalidOperationException()
    };

    private static BadRequestObjectResult BadInput(DormitoryResult.Invalid invalid)
    {
        var problem = new ValidationProblemDetails { Detail = invalid.Detail };
        if (invalid.Title is not null) problem.Title = invalid.Title;
        return new BadRequestObjectResult(problem);
    }
}
