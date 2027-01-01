using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Teaching.Contracts;

namespace Jiaowu.Api.Modules.Teaching.Application.Commands;

internal abstract record EquivalencyResult
{
    internal sealed record Missing : EquivalencyResult;
    internal sealed record Denied : EquivalencyResult;
    internal sealed record Saved : EquivalencyResult;
    internal sealed record Invalid(string Detail) : EquivalencyResult;
    internal sealed record Conflict(string Title) : EquivalencyResult;
    internal sealed record Created(Guid Id) : EquivalencyResult;
}

internal sealed class EquivalencyCommands(AppDbContext db, ICurrentUserDataScope scope)
{
    public async Task<EquivalencyResult> CreateAsync(CourseEquivalencyRuleRequest request, CancellationToken token)
    {
        if (request.OriginalCourseId == request.SubstituteCourseId)
            return new EquivalencyResult.Invalid(SharedResourceText.Get("Approvals.Substitution.CoursesMustDiffer"));
        var collegeId = scope.Current.RestrictedCollegeId;
        if (!await ScopedCourses(collegeId).AnyAsync(x => x.Id == request.OriginalCourseId, token) ||
            !await db.Courses.AnyAsync(x => x.Id == request.SubstituteCourseId, token))
            return new EquivalencyResult.Denied();
        if (request.MajorId.HasValue && !await db.Majors.AnyAsync(x => x.Id == request.MajorId && (!collegeId.HasValue || x.CollegeId == collegeId), token))
            return new EquivalencyResult.Invalid(SharedResourceText.Get("CourseEquivalencyRules.Messages.MajorOutsideScope"));
        if (await HasSameScopeRuleAsync(request, null, token))
            return Duplicate();
        var rule = new CourseEquivalencyRule { OriginalCourseId = request.OriginalCourseId, SubstituteCourseId = request.SubstituteCourseId,
            MajorId = request.MajorId, EffectiveGrade = request.EffectiveGrade, IsEnabled = request.IsEnabled, Notes = request.Notes?.Trim() };
        db.CourseEquivalencyRules.Add(rule);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException) { return Duplicate(); }
        return new EquivalencyResult.Created(rule.Id);
    }

    public async Task<EquivalencyResult> UpdateAsync(Guid id, CourseEquivalencyRuleRequest request, CancellationToken token)
    {
        var rule = await Scoped(scope.Current.RestrictedCollegeId).FirstOrDefaultAsync(x => x.Id == id, token);
        if (rule is null) return new EquivalencyResult.Missing();
        if (request.OriginalCourseId != rule.OriginalCourseId || request.SubstituteCourseId != rule.SubstituteCourseId)
            return new EquivalencyResult.Invalid(SharedResourceText.Get("CourseEquivalencyRules.Messages.CourseRelationshipImmutable"));
        var collegeId = scope.Current.RestrictedCollegeId;
        if (request.MajorId.HasValue && !await db.Majors.AnyAsync(x => x.Id == request.MajorId && (!collegeId.HasValue || x.CollegeId == collegeId), token))
            return new EquivalencyResult.Invalid(SharedResourceText.Get("CourseEquivalencyRules.Messages.MajorOutsideScope"));
        if (await HasSameScopeRuleAsync(request, id, token))
            return Duplicate();
        rule.MajorId = request.MajorId; rule.EffectiveGrade = request.EffectiveGrade; rule.IsEnabled = request.IsEnabled; rule.Notes = request.Notes?.Trim();
        await db.SaveChangesAsync(token);
        return new EquivalencyResult.Saved();
    }

    public async Task<EquivalencyResult> DeleteAsync(Guid id, CancellationToken token)
    {
        var rule = await Scoped(scope.Current.RestrictedCollegeId)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (rule is null) return new EquivalencyResult.Missing();
        if (await db.CourseSubstitutions.AnyAsync(
                x => x.CourseEquivalencyRuleId == id, token))
            return new EquivalencyResult.Conflict(SharedResourceText.Get("CourseEquivalencyRules.Messages.ReferencedRuleCannotDelete"));
        db.CourseEquivalencyRules.Remove(rule);
        await db.SaveChangesAsync(token);
        return new EquivalencyResult.Saved();
    }

    private Task<bool> HasSameScopeRuleAsync(
        CourseEquivalencyRuleRequest request,
        Guid? exceptId,
        CancellationToken token) => db.CourseEquivalencyRules.AnyAsync(x =>
            x.OriginalCourseId == request.OriginalCourseId &&
            x.SubstituteCourseId == request.SubstituteCourseId &&
            x.MajorId == request.MajorId &&
            x.EffectiveGrade == request.EffectiveGrade &&
            (!exceptId.HasValue || x.Id != exceptId.Value), token);

    private static EquivalencyResult Duplicate() =>
        new EquivalencyResult.Conflict(SharedResourceText.Get("CourseEquivalencyRules.Messages.ScopeRuleExists"));

    public IQueryable<CourseEquivalencyRule> Scoped(Guid? collegeId) => collegeId.HasValue
        ? db.CourseEquivalencyRules.Where(x => x.OriginalCourse!.CollegeId == collegeId.Value)
        : db.CourseEquivalencyRules;
    private IQueryable<Course> ScopedCourses(Guid? collegeId) => collegeId.HasValue
        ? db.Courses.Where(x => x.CollegeId == collegeId.Value) : db.Courses;
}
