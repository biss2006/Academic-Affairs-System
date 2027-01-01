using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Grades.Application;
using Jiaowu.Api.Modules.Grades.Application.Commands;
using Jiaowu.Api.Modules.Grades.Application.Queries;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/grades/sheets/{sheetId:guid}/discussion")]
public sealed class CourseDiscussionsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private DiscussionQueries Queries => new(db, currentUserDataScope);
    private DiscussionCommands Commands => new(db, currentUserDataScope);

    private ActionResult Respond(AnalyticsResult result) => result switch
    {
        AnalyticsResult.Data data => Ok(data.Value),
        AnalyticsResult.BadInput error => BadRequest(error.Message),
        AnalyticsResult.Invalid error => ValidationProblem(error.Detail),
        AnalyticsResult.Missing => NotFound(),
        AnalyticsResult.Denied => Forbid(),
        AnalyticsResult.Saved => NoContent(),
        _ => throw new InvalidOperationException()
    };

    [HttpGet("comments")]
    public async Task<ActionResult> GetComments(Guid sheetId, DateTime? beforeCreatedAt,
        Guid? beforeId, int pageSize = 30, CancellationToken cancellationToken = default) =>
        Respond(await Queries.GetCommentsAsync(sheetId, beforeCreatedAt, beforeId, pageSize, cancellationToken));

    [HttpPost("comments")]
    public async Task<ActionResult> CreateComment(Guid sheetId, CreateCourseDiscussionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.CreateCommentAsync(sheetId, request.Content, request.IsAnonymous, cancellationToken));

    [HttpGet("comments/{commentId:guid}/replies")]
    public async Task<ActionResult> GetReplies(
        Guid sheetId, Guid commentId, DateTime? afterCreatedAt, Guid? afterId,
        int pageSize = 30, CancellationToken cancellationToken = default) =>
        Respond(await Queries.GetRepliesAsync(sheetId, commentId, afterCreatedAt, afterId, pageSize, cancellationToken));

    [HttpPost("comments/{commentId:guid}/replies")]
    public async Task<ActionResult> CreateReply(Guid sheetId, Guid commentId,
        CreateCourseDiscussionRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.CreateReplyAsync(sheetId, commentId, request.Content, request.IsAnonymous, cancellationToken));

    [HttpPost("comments/{commentId:guid}/reactions/{reaction}")]
    public async Task<ActionResult> ToggleReaction(Guid sheetId, Guid commentId, string reaction,
        CancellationToken cancellationToken) =>
        Respond(await Commands.ToggleReactionAsync(sheetId, commentId, reaction, cancellationToken));

    [HttpDelete("comments/{commentId:guid}")]
    public async Task<ActionResult> DeleteComment(Guid sheetId, Guid commentId, CancellationToken cancellationToken) =>
        Respond(await Commands.DeleteCommentAsync(sheetId, commentId, cancellationToken));
}

public sealed record CreateCourseDiscussionRequest(string Content, bool IsAnonymous);
