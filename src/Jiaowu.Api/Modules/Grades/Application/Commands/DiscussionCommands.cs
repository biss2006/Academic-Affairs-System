using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed class DiscussionCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly DiscussionAccess access = new(db, currentUserDataScope);

    public async Task<AnalyticsResult> CreateCommentAsync(Guid sheetId, string? text, bool isAnonymous,
        CancellationToken cancellationToken)
    {
        var courseId = await access.GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return new AnalyticsResult.Missing();
        var content = text?.Trim();
        if (string.IsNullOrWhiteSpace(content) || content.Length > 1000)
            return new AnalyticsResult.Invalid(SharedResourceText.Get("CourseDiscussions.Messages.CommentLength"));
        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return new AnalyticsResult.Denied();
        db.GradeAnalyticsComments.Add(new GradeAnalyticsComment
        { CourseId = courseId.Value, AuthorUserId = userId, IsAnonymous = isAnonymous, Content = content });
        await db.SaveChangesAsync(cancellationToken);
        return new AnalyticsResult.Saved();
    }

    public async Task<AnalyticsResult> CreateReplyAsync(Guid sheetId, Guid commentId,
        string? text, bool isAnonymous, CancellationToken cancellationToken)
    {
        var courseId = await access.GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue || !await db.GradeAnalyticsComments.AnyAsync(x => x.Id == commentId && x.CourseId == courseId && x.ParentCommentId == null, cancellationToken)) return new AnalyticsResult.Missing();
        var content = text?.Trim();
        if (string.IsNullOrWhiteSpace(content) || content.Length > 1000) return new AnalyticsResult.Invalid(SharedResourceText.Get("CourseDiscussions.Messages.ReplyLength"));
        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return new AnalyticsResult.Denied();
        db.GradeAnalyticsComments.Add(new GradeAnalyticsComment { CourseId = courseId.Value, ParentCommentId = commentId, AuthorUserId = userId, IsAnonymous = isAnonymous, Content = content });
        await db.SaveChangesAsync(cancellationToken);
        return new AnalyticsResult.Saved();
    }

    public async Task<AnalyticsResult> ToggleReactionAsync(Guid sheetId, Guid commentId, string reaction,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<GradeAnalyticsCommentReactionType>(reaction, true, out var type)) return new AnalyticsResult.BadInput(SharedResourceText.Get("CourseDiscussions.Messages.UnsupportedReaction"));
        var courseId = await access.GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue || !await db.GradeAnalyticsComments.AnyAsync(x => x.Id == commentId && x.CourseId == courseId, cancellationToken)) return new AnalyticsResult.Missing();
        var userId = currentUserDataScope.Current.UserId;
        if (userId == Guid.Empty) return new AnalyticsResult.Denied();
        var existing = await db.GradeAnalyticsCommentReactions.SingleOrDefaultAsync(x => x.CommentId == commentId && x.UserId == userId && x.Type == type, cancellationToken);
        if (existing is null) db.GradeAnalyticsCommentReactions.Add(new GradeAnalyticsCommentReaction { CommentId = commentId, UserId = userId, Type = type });
        else db.GradeAnalyticsCommentReactions.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return new AnalyticsResult.Saved();
    }

    public async Task<AnalyticsResult> DeleteCommentAsync(Guid sheetId, Guid commentId, CancellationToken cancellationToken)
    {
        var courseId = await access.GetAccessibleCourseIdAsync(sheetId, cancellationToken);
        if (!courseId.HasValue) return new AnalyticsResult.Missing();
        var comment = await db.GradeAnalyticsComments.SingleOrDefaultAsync(x => x.Id == commentId && x.CourseId == courseId, cancellationToken);
        if (comment is null) return new AnalyticsResult.Missing();
        if (comment.AuthorUserId != currentUserDataScope.Current.UserId && !access.CanModerate()) return new AnalyticsResult.Denied();
        db.GradeAnalyticsComments.Remove(comment);
        await db.SaveChangesAsync(cancellationToken);
        return new AnalyticsResult.Saved();
    }
}
