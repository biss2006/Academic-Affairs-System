using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Auth;
using static Jiaowu.Api.Modules.Grades.Application.AnalyticsResult;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed class AnalyticsCommentQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly AnalyticsAccess access = new(db, currentUserDataScope);

    public async Task<AnalyticsResult> GetComments(
        Guid courseId,
        DateTime? beforeCreatedAt,
        Guid? beforeId,
        int pageSize = 30,
        CancellationToken cancellationToken = default)
    {
        if (!await access.CanAccessCommentCourseAsync(courseId, cancellationToken)) return new Missing();
        if (beforeCreatedAt.HasValue != beforeId.HasValue)
            return new BadInput(SharedResourceText.Get("GradeAnalytics.Messages.CommentCursorIncomplete"));

        pageSize = Math.Clamp(pageSize, 1, 50);
        var currentUserId = currentUserDataScope.Current.UserId;
        var canModerate = access.CanModerateComments();
        var source = db.GradeAnalyticsComments.AsNoTracking()
            .Where(x => x.CourseId == courseId && x.ParentCommentId == null);
        if (beforeCreatedAt.HasValue)
        {
            var cursorAt = beforeCreatedAt.Value;
            var cursorId = beforeId!.Value;
            source = source.Where(x => x.CreatedAt < cursorAt ||
                x.CreatedAt == cursorAt && x.Id.CompareTo(cursorId) < 0);
        }

        var rows = await source
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Join(db.Users.AsNoTracking(), comment => comment.AuthorUserId, user => user.Id,
                (comment, user) => new
                {
                    comment.Id,
                    comment.Content,
                    comment.IsAnonymous,
                    comment.CreatedAt,
                    AuthorName = comment.IsAnonymous ? "匿名用户" : user.DisplayName,
                    CanDelete = comment.AuthorUserId == currentUserId || canModerate,
                    ReplyCount = db.GradeAnalyticsComments.Count(reply => reply.ParentCommentId == comment.Id),
                    LikeCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Like),
                    InsightfulCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Insightful),
                    AgreeCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Agree),
                    HoorayCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Hooray),
                    HeartCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Heart),
                    RocketCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Rocket),
                    EyesCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Eyes),
                    LaughCount = db.GradeAnalyticsCommentReactions.Count(reaction => reaction.CommentId == comment.Id && reaction.Type == GradeAnalyticsCommentReactionType.Laugh),
                    HasLiked = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Like),
                    HasInsightful = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Insightful),
                    HasAgreed = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Agree),
                    HasHoorayed = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Hooray),
                    HasHearted = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Heart),
                    HasRocketed = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Rocket),
                    HasEyed = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Eyes),
                    HasLaughed = db.GradeAnalyticsCommentReactions.Any(reaction => reaction.CommentId == comment.Id && reaction.UserId == currentUserId && reaction.Type == GradeAnalyticsCommentReactionType.Laugh)
                })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return new Data(new
        {
            Items = items,
            HasMore = hasMore,
            NextCursor = hasMore && last is not null
                ? new { last.CreatedAt, last.Id }
                : null
        });
    }

    public async Task<AnalyticsResult> GetReplies(
        Guid courseId, Guid commentId, DateTime? afterCreatedAt, Guid? afterId,
        int pageSize = 30, CancellationToken cancellationToken = default)
    {
        if (!await access.CanAccessCommentCourseAsync(courseId, cancellationToken)) return new Missing();
        if (afterCreatedAt.HasValue != afterId.HasValue) return new BadInput(SharedResourceText.Get("GradeAnalytics.Messages.ReplyCursorIncomplete"));
        pageSize = Math.Clamp(pageSize, 1, 50);
        var currentUserId = currentUserDataScope.Current.UserId;
        var canModerate = access.CanModerateComments();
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
                    CanDelete = comment.AuthorUserId == currentUserId || canModerate })
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return new Data(new { Items = items, HasMore = hasMore,
            NextCursor = hasMore && last is not null ? new { last.CreatedAt, last.Id } : null });
    }
}
