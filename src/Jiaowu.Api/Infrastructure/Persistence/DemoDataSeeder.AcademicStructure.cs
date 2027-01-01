using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DemoDataSeeder
{
    private async Task SeedAcademicTermAsync(CancellationToken cancellationToken)
    {
        db.AcademicTerms.Add(new AcademicTerm
        {
            Code = "2026-2027-1",
            Name = "2026—2027 学年第一学期",
            AcademicYear = "2026-2027",
            Season = TermSeason.Autumn,
            StartDate = new DateOnly(2026, 9, 7),
            EndDate = new DateOnly(2027, 1, 17),
            IsCurrent = true
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedClassroomsAsync(
        Guid campusId,
        CancellationToken cancellationToken)
    {
        var building = new Building
        {
            Code = "J1",
            Name = "第一教学楼",
            CampusId = campusId
        };
        db.Buildings.Add(building);
        for (var floor = 1; floor <= 5; floor++)
        {
            for (var room = 1; room <= 6; room++)
            {
                var roomNumber = floor * 100 + room;
                db.Classrooms.Add(new Classroom
                {
                    Code = $"J1-{roomNumber}",
                    Name = $"J1-{roomNumber}",
                    BuildingId = building.Id,
                    Capacity = room % 3 == 0 ? 120 : 60,
                    RoomType = room % 3 == 0 ? "多媒体阶梯教室" : "多媒体教室",
                    Equipment = "投影、扩音、网络"
                });
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedCollegesAsync(Guid campusId, CancellationToken cancellationToken)
    {
        var existingCodes = (await db.Colleges
            .Select(x => x.Code)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = CollegeDefinitions
            .Where(x => !existingCodes.Contains(x.Code))
            .Select((x, index) => new College
            {
                Code = x.Code,
                Name = x.Name,
                ShortName = x.ShortName,
                CampusId = campusId,
                SortOrder = (index + 1) * 10
            })
            .ToList();
        if (additions.Count == 0) return;
        db.Colleges.AddRange(additions);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedMajorsAsync(CancellationToken cancellationToken)
    {
        var colleges = await db.Colleges
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var existingCodes = (await db.Majors
            .Select(x => x.Code)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = new List<Major>();
        foreach (var collegeDefinition in CollegeDefinitions)
        {
            if (!colleges.TryGetValue(collegeDefinition.Code, out var college)) continue;
            for (var index = 0; index < collegeDefinition.Majors.Count; index++)
            {
                var definition = collegeDefinition.Majors[index];
                if (existingCodes.Contains(definition.Code)) continue;
                additions.Add(new Major
                {
                    Code = definition.Code,
                    Name = definition.Name,
                    CollegeId = college.Id,
                    DegreeType = definition.DegreeType,
                    SchoolingYears = definition.SchoolingYears,
                    SortOrder = (index + 1) * 10
                });
            }
        }
        if (additions.Count == 0) return;
        db.Majors.AddRange(additions);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedClassesAsync(CancellationToken cancellationToken)
    {
        var targetMajorCodes = CollegeDefinitions
            .SelectMany(x => x.Majors)
            .Select(x => x.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var majors = (await db.Majors
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken))
            .Where(x => targetMajorCodes.Contains(x.Code))
            .ToList();
        var majorIds = majors.Select(x => x.Id).ToHashSet();
        var existingClasses = (await db.AdministrativeClasses
            .Where(x => x.Grade == Grade)
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken))
            .Where(x => majorIds.Contains(x.MajorId))
            .ToList();
        var existingCodes = (await db.AdministrativeClasses
            .Select(x => x.Code)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = new List<AdministrativeClass>();
        foreach (var major in majors)
        {
            var currentCount = existingClasses.Count(x => x.MajorId == major.Id);
            for (var section = currentCount + 1; section <= ClassesPerMajor; section++)
            {
                var code = CreateAvailableCode(
                    $"{major.Code}-{Grade}-{section:D2}",
                    existingCodes);
                additions.Add(new AdministrativeClass
                {
                    Code = code,
                    Name = $"{major.Name}{Grade}级{section}班",
                    MajorId = major.Id,
                    Grade = Grade,
                    CounselorName = $"{CounselorSurnames[(section + major.Code.Length) % CounselorSurnames.Length]}老师",
                    SortOrder = section * 10
                });
            }
        }
        if (additions.Count == 0) return;
        db.AdministrativeClasses.AddRange(additions);
        await db.SaveChangesAsync(cancellationToken);
    }
}
