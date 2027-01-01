using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DemoDataSeeder
{
    private async Task SeedCoursesAsync(CancellationToken cancellationToken)
    {
        var colleges = await db.Colleges
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var categories = await db.CourseCategories
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var existingCodes = (await db.Courses
            .Select(x => x.Code)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = new List<Course>();

        foreach (var definition in PublicCourseDefinitions)
        {
            if (existingCodes.Contains(definition.Code) ||
                !colleges.TryGetValue(definition.CollegeCode, out var college) ||
                !categories.TryGetValue(definition.CategoryCode, out var category))
                continue;
            additions.Add(new Course
            {
                Code = definition.Code,
                Name = definition.Name,
                CollegeId = college.Id,
                CourseCategoryId = category.Id,
                Credits = definition.Credits,
                TotalHours = definition.TotalHours,
                LectureHours = definition.LectureHours,
                PracticeHours = definition.TotalHours - definition.LectureHours,
                Nature = definition.Nature,
                AssessmentMethod = definition.AssessmentMethod,
                Description = "生产演示环境公共课程测试数据。"
            });
        }

        foreach (var collegeDefinition in CollegeDefinitions)
        {
            if (!colleges.TryGetValue(collegeDefinition.Code, out var college)) continue;
            for (var index = 0; index < collegeDefinition.ProfessionalCourses.Count; index++)
            {
                var code = $"{collegeDefinition.Code}D{index + 1:D2}";
                if (existingCodes.Contains(code)) continue;
                var nature = index switch
                {
                    < 4 => CourseNature.MajorRequired,
                    < 6 => CourseNature.MajorElective,
                    _ => CourseNature.Practice
                };
                var categoryCode = nature == CourseNature.Practice ? "PRACTICE" : "MAJOR";
                additions.Add(new Course
                {
                    Code = code,
                    Name = collegeDefinition.ProfessionalCourses[index],
                    CollegeId = college.Id,
                    CourseCategoryId = categories[categoryCode].Id,
                    Credits = nature switch
                    {
                        CourseNature.MajorRequired => index % 2 == 0 ? 3m : 3.5m,
                        _ => 2m
                    },
                    TotalHours = nature switch
                    {
                        CourseNature.MajorRequired => index % 2 == 0 ? 48 : 56,
                        CourseNature.MajorElective => 32,
                        _ => 48
                    },
                    LectureHours = nature == CourseNature.Practice ? 8 :
                        nature == CourseNature.MajorElective ? 24 :
                        index % 2 == 0 ? 40 : 48,
                    PracticeHours = nature == CourseNature.Practice ? 40 :
                        nature == CourseNature.MajorElective ? 8 : 8,
                    Nature = nature,
                    AssessmentMethod = nature == CourseNature.Practice
                        ? AssessmentMethod.Assessment
                        : AssessmentMethod.Examination,
                    Description = $"由{collegeDefinition.Name}开设的专业课程测试数据。"
                });
            }
        }
        if (additions.Count == 0) return;
        db.Courses.AddRange(additions);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedTeacherCourseApplicationsAsync(CancellationToken cancellationToken)
    {
        var term = await db.AcademicTerms
            .OrderByDescending(x => x.IsCurrent)
            .ThenByDescending(x => x.StartDate)
            .FirstOrDefaultAsync(cancellationToken);
        if (term is null) return;

        var collegeCodes = CollegeDefinitions
            .Select(x => x.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var colleges = (await db.Colleges
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken))
            .Where(x => collegeCodes.Contains(x.Code))
            .ToList();
        var collegeIds = colleges.Select(x => x.Id).ToHashSet();
        var teachers = (await db.Teachers
            .Where(x => x.Status == TeacherStatus.Active)
            .OrderBy(x => x.TeacherNumber)
            .ToListAsync(cancellationToken))
            .Where(x => collegeIds.Contains(x.CollegeId))
            .ToList();
        var courses = (await db.Courses
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken))
            .Where(x => collegeIds.Contains(x.CollegeId))
            .ToList();
        var publicCourses = courses
            .Where(x => x.Nature is CourseNature.GeneralRequired or CourseNature.GeneralElective)
            .ToList();
        if (publicCourses.Count == 0) return;

        var existing = (await db.TeacherCourseApplications
            .Where(x => x.AcademicTermId == term.Id)
            .Select(x => new { x.TeacherId, x.CourseId })
            .ToListAsync(cancellationToken))
            .Select(x => (x.TeacherId, x.CourseId))
            .ToHashSet();
        var additions = new List<TeacherCourseApplication>();
        foreach (var teacher in teachers)
        {
            var professionalCourses = courses
                .Where(x => x.CollegeId == teacher.CollegeId &&
                            x.Nature is (CourseNature.MajorRequired or
                                CourseNature.MajorElective or CourseNature.Practice))
                .Take(4);
            var collegePublicCourses = publicCourses
                .Where(x => x.CollegeId == teacher.CollegeId)
                .ToList();
            var selectedPublicCourses = collegePublicCourses
                .Take(2);
            foreach (var course in professionalCourses
                         .Concat(selectedPublicCourses)
                         .DistinctBy(x => x.Id))
            {
                if (!existing.Add((teacher.Id, course.Id))) continue;
                additions.Add(new TeacherCourseApplication
                {
                    AcademicTermId = term.Id,
                    TeacherId = teacher.Id,
                    CourseId = course.Id,
                    Status = TeacherCourseApplicationStatus.Approved,
                    Statement = "生产演示环境批量生成的授课意向。",
                    ReviewComment = "测试数据自动审核通过。",
                    SubmittedAt = DateTime.UtcNow.AddDays(-7),
                    ReviewedAt = DateTime.UtcNow.AddDays(-6)
                });
            }
        }
        if (additions.Count == 0) return;
        db.TeacherCourseApplications.AddRange(additions);
        await db.SaveChangesAsync(cancellationToken);
    }
}
