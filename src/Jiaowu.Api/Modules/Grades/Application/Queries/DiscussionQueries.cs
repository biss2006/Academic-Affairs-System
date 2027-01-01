using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed class DiscussionQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly DiscussionAccess access = new(db, currentUserDataScope);

    public async Task<AnalyticsResult> GetCommentsAsync(Guid sheetId, DateTime? beforeCreatedAt,
        Guid? beforeId, int pageSize = 30, CancellationToken cancellationToken = default)
    {
        var anonymous = SharedResourceText.Get("CourseDiscussions.Messages.Anonymous");
        var canModerate = access.CanModerate();
        var courseId = await access.GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return new AnalyticsResult.Missing();
        if (beforeCreatedAt.HasValue != beforeId.HasValue) return new AnalyticsResult.BadInput(SharedResourceText.Get("CourseDiscussions.Messages.CommentCursorIncomplete"));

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
                    AuthorName = comment.IsAnonymous ? anonymous : user.DisplayName,
                    CanDelete = comment.AuthorUserId == userId || canModerate,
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
        return new AnalyticsResult.Data(new { Items = items, HasMore = hasMore,
            NextCursor = hasMore && last is not null ? new { last.CreatedAt, last.Id } : null });
    }

    public async Task<AnalyticsResult> GetRepliesAsync(
        Guid sheetId, Guid commentId, DateTime? afterCreatedAt, Guid? afterId,
        int pageSize = 30, CancellationToken cancellationToken = default)
    {
        var anonymous = SharedResourceText.Get("CourseDiscussions.Messages.Anonymous");
        var canModerate = access.CanModerate();
        var courseId = await access.GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return new AnalyticsResult.Missing();
        if (afterCreatedAt.HasValue != afterId.HasValue) return new AnalyticsResult.BadInput(SharedResourceText.Get("CourseDiscussions.Messages.ReplyCursorIncomplete"));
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
                    AuthorName = comment.IsAnonymous ? anonymous : user.DisplayName,
                    CanDelete = comment.AuthorUserId == userId || canModerate })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return new AnalyticsResult.Data(new { Items = items, HasMore = hasMore,
            NextCursor = hasMore && last is not null ? new { last.CreatedAt, last.Id } : null });
    }
}
