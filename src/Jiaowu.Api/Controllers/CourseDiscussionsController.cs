using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/grades/sheets/{sheetId:guid}/discussion")]
public sealed class CourseDiscussionsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    [HttpGet("comments")]
    public async Task<ActionResult> GetComments(Guid sheetId, DateTime? beforeCreatedAt,
        Guid? beforeId, int pageSize = 30, CancellationToken cancellationToken = default)
    {
        var courseId = await GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return NotFound();
        if (beforeCreatedAt.HasValue != beforeId.HasValue) return BadRequest(SharedResourceText.Get("CourseDiscussions.Messages.CommentCursorIncomplete"));

        pageSize = Math.Clamp(pageSize, 1, 50);
        var userId = currentUserDataScope.Current.UserId;
        var source = db.GradeAnalyticsComments.AsNoTracking()
            .Where(x => x.CourseId == courseId && x.ParentCommentId == null);
        if (beforeCreatedAt.HasValue)
        {
            var cursorAt = beforeCreatedAt.Value;
            var cursorId = beforeId!.Value;
            source = source.Where(x => x.CreatedAt < cursorAt ||
                x.CreatedAt == cursorAt && x.Id.CompareTo(cursorId) < 0);
        }

        var rows = await source.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Join(db.Users.AsNoTracking(), comment => comment.AuthorUserId, user => user.Id,
                (comment, user) => new
                {
                    comment.Id, comment.Content, comment.IsAnonymous, comment.CreatedAt,
                    AuthorName = comment.IsAnonymous ? "匿名用户" : user.DisplayName,
                    CanDelete = comment.AuthorUserId == userId || CanModerate(),
                    ReplyCount = db.GradeAnalyticsComments.Count(reply => reply.ParentCommentId == comment.Id),
                    LikeCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Like),
                    InsightfulCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Insightful),
                    AgreeCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Agree),
                    HoorayCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Hooray),
                    HeartCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Heart),
                    RocketCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Rocket),
                    EyesCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Eyes),
                    LaughCount = db.GradeAnalyticsCommentReactions.Count(x => x.CommentId == comment.Id && x.Type == GradeAnalyticsCommentReactionType.Laugh),
                    HasLiked = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Like),
                    HasInsightful = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Insightful),
                    HasAgreed = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Agree),
                    HasHoorayed = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Hooray),
                    HasHearted = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Heart),
                    HasRocketed = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Rocket),
                    HasEyed = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Eyes),
                    HasLaughed = db.GradeAnalyticsCommentReactions.Any(x => x.CommentId == comment.Id && x.UserId == userId && x.Type == GradeAnalyticsCommentReactionType.Laugh)
                }).ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return Ok(new { Items = items, HasMore = hasMore,
            NextCursor = hasMore && last is not null ? new { last.CreatedAt, last.Id } : null });
    }

    [HttpPost("comments")]
    public async Task<ActionResult> CreateComment(Guid sheetId, CreateCourseDiscussionRequest request,
        CancellationToken cancellationToken)
    {
        var courseId = await GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return NotFound();
        var content = request.Content?.Trim();
        if (string.IsNullOrWhiteSpace(content) || content.Length > 1000)
            return ValidationProblem(SharedResourceText.Get("CourseDiscussions.Messages.CommentLength"));
        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return Forbid();
        db.GradeAnalyticsComments.Add(new GradeAnalyticsComment
        { CourseId = courseId.Value, AuthorUserId = userId, IsAnonymous = request.IsAnonymous, Content = content });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("comments/{commentId:guid}/replies")]
    public async Task<ActionResult> GetReplies(
        Guid sheetId, Guid commentId, DateTime? afterCreatedAt, Guid? afterId,
        int pageSize = 30, CancellationToken cancellationToken = default)
    {
        var courseId = await GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return NotFound();
        if (afterCreatedAt.HasValue != afterId.HasValue) return BadRequest(SharedResourceText.Get("CourseDiscussions.Messages.ReplyCursorIncomplete"));
        pageSize = Math.Clamp(pageSize, 1, 50);
        var userId = currentUserDataScope.Current.UserId;
        var source = db.GradeAnalyticsComments.AsNoTracking()
            .Where(x => x.CourseId == courseId && x.ParentCommentId == commentId);
        if (afterCreatedAt.HasValue)
        {
            var cursorAt = afterCreatedAt.Value;
            var cursorId = afterId!.Value;
            source = source.Where(x => x.CreatedAt > cursorAt ||
                x.CreatedAt == cursorAt && x.Id.CompareTo(cursorId) > 0);
        }
        var rows = await source.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Take(pageSize + 1)
            .Join(db.Users.AsNoTracking(), comment => comment.AuthorUserId, user => user.Id,
                (comment, user) => new { comment.Id, comment.Content, comment.IsAnonymous, comment.CreatedAt,
                    AuthorName = comment.IsAnonymous ? "匿名用户" : user.DisplayName,
                    CanDelete = comment.AuthorUserId == userId || CanModerate() })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return Ok(new { Items = items, HasMore = hasMore,
            NextCursor = hasMore && last is not null ? new { last.CreatedAt, last.Id } : null });
    }

    [HttpPost("comments/{commentId:guid}/replies")]
    public async Task<ActionResult> CreateReply(Guid sheetId, Guid commentId,
        CreateCourseDiscussionRequest request, CancellationToken cancellationToken)
    {
        var courseId = await GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue || !await db.GradeAnalyticsComments.AnyAsync(x => x.Id == commentId && x.CourseId == courseId && x.ParentCommentId == null, cancellationToken)) return NotFound();
        var content = request.Content?.Trim();
        if (string.IsNullOrWhiteSpace(content) || content.Length > 1000) return ValidationProblem(SharedResourceText.Get("CourseDiscussions.Messages.ReplyLength"));
        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return Forbid();
        db.GradeAnalyticsComments.Add(new GradeAnalyticsComment { CourseId = courseId.Value, ParentCommentId = commentId, AuthorUserId = userId, IsAnonymous = request.IsAnonymous, Content = content });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("comments/{commentId:guid}/reactions/{reaction}")]
    public async Task<ActionResult> ToggleReaction(Guid sheetId, Guid commentId, string reaction,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<GradeAnalyticsCommentReactionType>(reaction, true, out var type)) return BadRequest(SharedResourceText.Get("CourseDiscussions.Messages.UnsupportedReaction"));
        var courseId = await GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue || !await db.GradeAnalyticsComments.AnyAsync(x => x.Id == commentId && x.CourseId == courseId, cancellationToken)) return NotFound();
        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return Forbid();
        var existing = await db.GradeAnalyticsCommentReactions.SingleOrDefaultAsync(x => x.CommentId == commentId && x.UserId == userId && x.Type == type, cancellationToken);
        if (existing is null) db.GradeAnalyticsCommentReactions.Add(new GradeAnalyticsCommentReaction { CommentId = commentId, UserId = userId, Type = type });
        else db.GradeAnalyticsCommentReactions.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("comments/{commentId:guid}")]
    public async Task<ActionResult> DeleteComment(Guid sheetId, Guid commentId, CancellationToken cancellationToken)
    {
        var courseId = await GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return NotFound();
        var comment = await db.GradeAnalyticsComments.SingleOrDefaultAsync(x => x.Id == commentId && x.CourseId == courseId, cancellationToken);
        if (comment is null) return NotFound();
        if (comment.AuthorUserId != currentUserDataScope.Current.UserId && !CanModerate()) return Forbid();
        db.GradeAnalyticsComments.Remove(comment);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private bool CanModerate() => currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
        currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin);

    private async Task<Guid?> GetAccessibleCourseIdAsync(Guid sheetId, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var sheet = await db.GradeSheets.AsNoTracking().Where(x => x.Id == sheetId)
            .Select(x => new { x.Status, x.TeachingTask!.CourseId, CourseCollegeId = x.TeachingTask.Course!.CollegeId })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return null;
        if (scope.IsInRole(SystemRoles.Student))
        {
            if (sheet.Status != GradeSheetStatus.Published) return null;
            return await db.GradeRecords.AsNoTracking().AnyAsync(x => x.GradeSheetId == sheetId && x.Student!.UserId == scope.UserId, cancellationToken)
                ? sheet.CourseId : null;
        }
        if (scope.Scope == DataScope.All) return sheet.CourseId;
        if (scope.Scope == DataScope.College && scope.CanAccessCollege(sheet.CourseCollegeId)) return sheet.CourseId;
        if (scope.IsInRole(SystemRoles.Teacher))
            return await db.TeachingTasks.AsNoTracking().AnyAsync(x =>
                x.CourseId == sheet.CourseId && x.Teachers.Any(t => t.Teacher!.UserId == scope.UserId),
                cancellationToken) ? sheet.CourseId : null;
        if (scope.IsInRole(SystemRoles.Counselor))
            return await db.GradeRecords.AsNoTracking().AnyAsync(x => x.GradeSheetId == sheetId && x.Student!.AdministrativeClass!.CounselorUserId == scope.UserId, cancellationToken) ? sheet.CourseId : null;
        return null;
    }
}

public sealed record CreateCourseDiscussionRequest(string Content, bool IsAnonymous);
