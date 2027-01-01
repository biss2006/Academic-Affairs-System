using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DemoDataSeeder
{
    private async Task SeedTeachersAsync(CancellationToken cancellationToken)
    {
        var collegeCodes = CollegeDefinitions
            .Select(x => x.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var colleges = (await db.Colleges
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken))
            .Where(x => collegeCodes.Contains(x.Code))
            .ToList();
        var collegeIds = colleges.Select(x => x.Id).ToHashSet();
        var existingTeachers = (await db.Teachers
            .ToListAsync(cancellationToken))
            .Where(x => collegeIds.Contains(x.CollegeId))
            .ToList();
        var existingNumbers = (await db.Teachers
            .Select(x => x.TeacherNumber)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = new List<Teacher>();
        for (var collegeIndex = 0; collegeIndex < colleges.Count; collegeIndex++)
        {
            var college = colleges[collegeIndex];
            var currentCount = existingTeachers.Count(x => x.CollegeId == college.Id);
            for (var position = currentCount + 1; position <= TeachersPerCollege; position++)
            {
                var teacherNumber = CreateAvailableCode(
                    $"T26{collegeIndex + 1:D2}{position:D3}",
                    existingNumbers);
                additions.Add(new Teacher
                {
                    TeacherNumber = teacherNumber,
                    Name = BuildPersonName(collegeIndex, position),
                    Gender = position % 2 == 0 ? Gender.Female : Gender.Male,
                    CollegeId = college.Id,
                    Title = TeacherTitles[(position - 1) % TeacherTitles.Length],
                    Status = TeacherStatus.Active,
                    HireDate = new DateOnly(2012 + position, 7, 1),
                    Email = $"{teacherNumber.ToLowerInvariant()}@example.edu.cn",
                    Notes = "生产演示环境批量测试教师。"
                });
            }
        }
        if (additions.Count == 0) return;
        db.Teachers.AddRange(additions);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedStudentsAsync(CancellationToken cancellationToken)
    {
        var targetMajorCodes = CollegeDefinitions
            .SelectMany(x => x.Majors)
            .Select(x => x.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targetMajorIds = (await db.Majors
            .Select(x => new { x.Id, x.Code })
            .ToListAsync(cancellationToken))
            .Where(x => targetMajorCodes.Contains(x.Code))
            .Select(x => x.Id)
            .ToHashSet();
        var classes = (await db.AdministrativeClasses
            .Where(x => x.Grade == Grade)
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken))
            .Where(x => targetMajorIds.Contains(x.MajorId))
            .ToList();
        var classIds = classes.Select(x => x.Id).ToHashSet();
        var existingStudents = (await db.Students
            .ToListAsync(cancellationToken))
            .Where(x => classIds.Contains(x.AdministrativeClassId))
            .ToList();
        var existingNumbers = (await db.Students
            .Select(x => x.StudentNumber)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = new List<Student>();
        for (var classIndex = 0; classIndex < classes.Count; classIndex++)
        {
            var administrativeClass = classes[classIndex];
            var existingCount = existingStudents.Count(x =>
                x.AdministrativeClassId == administrativeClass.Id);
            var candidate = 1;
            while (existingCount + additions.Count(x =>
                       x.AdministrativeClassId == administrativeClass.Id) < StudentsPerClass)
            {
                var studentNumber = $"{Grade}{classIndex + 1:D3}{candidate:D3}";
                candidate++;
                if (!existingNumbers.Add(studentNumber)) continue;
                additions.Add(new Student
                {
                    StudentNumber = studentNumber,
                    Name = BuildPersonName(classIndex, candidate + 5),
                    Gender = candidate % 2 == 0 ? Gender.Male : Gender.Female,
                    AdministrativeClassId = administrativeClass.Id,
                    EnrollmentYear = Grade,
                    EnrollmentDate = new DateOnly(Grade, 9, 7),
                    DateOfBirth = new DateOnly(2007 + candidate % 2, candidate % 12 + 1,
                        candidate % 27 + 1),
                    Status = StudentStatus.Active,
                    Email = $"{studentNumber}@student.example.edu.cn",
                    Notes = "生产演示环境批量测试学生。"
                });
            }
        }
        if (additions.Count == 0) return;
        db.Students.AddRange(additions);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string BuildPersonName(int groupIndex, int position)
    {
        var surname = Surnames[(groupIndex + position) % Surnames.Length];
        var givenName = GivenNames[
            (groupIndex * 7 + position * 3) % GivenNames.Length];
        return surname + givenName;
    }

    private static readonly string[] Surnames =
        ["王", "李", "张", "刘", "陈", "杨", "黄", "赵", "吴", "周", "徐", "孙", "马", "朱", "胡", "郭", "何", "高", "林", "罗"];

    private static readonly string[] GivenNames =
        ["明远", "知夏", "嘉树", "雨桐", "思源", "若溪", "景行", "书雅", "子涵", "浩然", "清越", "语晨", "承宇", "欣怡", "博文", "婉宁", "俊逸", "安然", "泽楷", "可心"];

    private static readonly string[] CounselorSurnames =
        ["陈", "林", "周", "王", "李", "张", "刘", "赵"];

    private static readonly string[] TeacherTitles =
        ["教授", "副教授", "讲师", "讲师", "副教授", "实验师", "讲师", "教授"];
}
