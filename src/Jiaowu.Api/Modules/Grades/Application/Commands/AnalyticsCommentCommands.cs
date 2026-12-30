using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Grades.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Auth;
using static Jiaowu.Api.Modules.Grades.Application.AnalyticsResult;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed class AnalyticsCommentCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly AnalyticsAccess access = new(db, currentUserDataScope);

    public async Task<AnalyticsResult> CreateComment(
        Guid courseId,
        CreateGradeAnalyticsCommentRequest request,
        CancellationToken cancellationToken)
    {
        if (!await access.CanAccessCommentCourseAsync(courseId, cancellationToken)) return new Missing();
        var content = request.Content?.Trim();
        if (string.IsNullOrWhiteSpace(content))
            return new Invalid(SharedResourceText.Get("GradeAnalytics.Messages.CommentRequired"));
        if (content.Length > 1000)
            return new Invalid(SharedResourceText.Get("GradeAnalytics.Messages.CommentTooLong"));

        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return new Denied();

        var comment = new GradeAnalyticsComment
        {
            CourseId = courseId,
            AuthorUserId = userId,
            IsAnonymous = request.IsAnonymous,
            Content = content
        };
        db.GradeAnalyticsComments.Add(comment);
        await db.SaveChangesAsync(cancellationToken);
        return new CommentCreated(courseId);
    }

    public async Task<AnalyticsResult> CreateReply(Guid courseId, Guid commentId,
        CreateGradeAnalyticsCommentRequest request, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessCommentCourseAsync(courseId, cancellationToken)) return new Missing();
        if (!await db.GradeAnalyticsComments.AnyAsync(x => x.Id == commentId && x.CourseId == courseId && x.ParentCommentId == null, cancellationToken)) return new Missing();
        var content = request.Content?.Trim();
        if (string.IsNullOrWhiteSpace(content) || content.Length > 1000) return new Invalid(SharedResourceText.Get("GradeAnalytics.Messages.ReplyLength"));
        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return new Denied();
        db.GradeAnalyticsComments.Add(new GradeAnalyticsComment { CourseId = courseId, ParentCommentId = commentId, AuthorUserId = userId, IsAnonymous = request.IsAnonymous, Content = content });
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<AnalyticsResult> ToggleReaction(Guid courseId, Guid commentId, string reaction, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<GradeAnalyticsCommentReactionType>(reaction, true, out var type)) return new BadInput(SharedResourceText.Get("GradeAnalytics.Messages.UnsupportedReaction"));
        if (!await access.CanAccessCommentCourseAsync(courseId, cancellationToken)) return new Missing();
        if (!await db.GradeAnalyticsComments.AnyAsync(x => x.Id == commentId && x.CourseId == courseId, cancellationToken)) return new Missing();
        var userId = currentUserDataScope.Current.UserId;
        var existing = await db.GradeAnalyticsCommentReactions.SingleOrDefaultAsync(x => x.CommentId == commentId && x.UserId == userId && x.Type == type, cancellationToken);
        if (existing is null) db.GradeAnalyticsCommentReactions.Add(new GradeAnalyticsCommentReaction { CommentId = commentId, UserId = userId, Type = type }); else db.GradeAnalyticsCommentReactions.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    public async Task<AnalyticsResult> DeleteComment(Guid id, CancellationToken cancellationToken)
    {
        var comment = await db.GradeAnalyticsComments
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (comment is null) return new Missing();
        if (comment.AuthorUserId != currentUserDataScope.Current.UserId && !access.CanModerateComments())
            return new Denied();

        db.GradeAnalyticsComments.Remove(comment);
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }
}
