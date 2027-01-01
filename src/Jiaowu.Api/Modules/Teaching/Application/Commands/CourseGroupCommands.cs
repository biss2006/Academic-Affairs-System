using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Teaching.Contracts;

namespace Jiaowu.Api.Modules.Teaching.Application.Commands;

internal abstract record GroupChange
{
    internal sealed record Created(Guid Id) : GroupChange;
    internal sealed record Saved : GroupChange;
    internal sealed record Missing : GroupChange;
    internal sealed record Invalid(string Detail) : GroupChange;
    internal sealed record Duplicate : GroupChange;
}

internal sealed class CourseGroupCommands(AppDbContext db)
{
    public async Task<GroupChange> CreateAsync(
        CourseGroupRequest request,
        CancellationToken cancellationToken)
    {
        var group = new CourseGroup
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            Description = Normalize(request.Description)
        };
        db.CourseGroups.Add(group);
        return await SaveAsync(group.Id, cancellationToken);
    }

    public async Task<GroupChange> UpdateAsync(
        Guid id,
        CourseGroupRequest request,
        CancellationToken cancellationToken)
    {
        var group = await db.CourseGroups.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (group is null) return new GroupChange.Missing();
        group.Code = request.Code.Trim();
        group.Name = request.Name.Trim();
        group.Description = Normalize(request.Description);
        return await SaveAsync(null, cancellationToken);
    }

    public async Task<GroupChange> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var group = await db.CourseGroups.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (group is null) return new GroupChange.Missing();
        db.CourseGroups.Remove(group);
        return await SaveAsync(null, cancellationToken);
    }

    public async Task<GroupChange> AddCourseAsync(
        Guid id,
        CourseGroupCourseRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.CourseGroups.AnyAsync(x => x.Id == id, cancellationToken)) return new GroupChange.Missing();
        if (!await db.Courses.AnyAsync(x => x.Id == request.CourseId && x.IsEnabled, cancellationToken))
            return new GroupChange.Invalid(SharedResourceText.Get("CourseGroups.Messages.CourseUnavailable"));
        db.CourseGroupCourses.Add(new CourseGroupCourse
        {
            CourseGroupId = id,
            CourseId = request.CourseId,
            RecommendedSemester = request.RecommendedSemester
        });
        return await SaveAsync(id, cancellationToken);
    }

    public async Task<GroupChange> UpdateCourseAsync(
        Guid id,
        Guid courseId,
        CourseGroupCourseSemesterRequest request,
        CancellationToken cancellationToken)
    {
        var item = await db.CourseGroupCourses.FirstOrDefaultAsync(
            x => x.CourseGroupId == id && x.CourseId == courseId,
            cancellationToken);
        if (item is null) return new GroupChange.Missing();
        item.RecommendedSemester = request.RecommendedSemester;
        return await SaveAsync(null, cancellationToken);
    }

    public async Task<GroupChange> RemoveCourseAsync(
        Guid id,
        Guid courseId,
        CancellationToken cancellationToken)
    {
        var item = await db.CourseGroupCourses.FirstOrDefaultAsync(
            x => x.CourseGroupId == id && x.CourseId == courseId,
            cancellationToken);
        if (item is null) return new GroupChange.Missing();
        db.CourseGroupCourses.Remove(item);
        return await SaveAsync(null, cancellationToken);
    }

    private async Task<GroupChange> SaveAsync(Guid? createdId, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return createdId is Guid id ? new GroupChange.Created(id) : new GroupChange.Saved();
        }
        catch (DbUpdateException)
        {
            return new GroupChange.Duplicate();
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
