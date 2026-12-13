using System.Text;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Queries;

internal abstract record MoodleExportResult
{
    public sealed record Missing : MoodleExportResult;
    public sealed record Forbidden : MoodleExportResult;
    public sealed record Invalid(string Detail) : MoodleExportResult;
    public sealed record Download(byte[] Content, string TitleKey, string Code) : MoodleExportResult;
}

internal sealed class MoodleRosterExport(
    AppDbContext db, ICurrentUserDataScope currentUserDataScope, TeachingRosterQueries teaching)
{
    public async Task<MoodleExportResult> ForTaskAsync(
        Guid id, string courseShortName, string? groupName, bool includeTeachers,
        string? teacherRole, CancellationToken cancellationToken)
    {
        var task = await teaching.GetAssignedTeachingTaskAsync(id, cancellationToken);
        if (task is null) return new MoodleExportResult.Missing();
        courseShortName = courseShortName?.Trim() ?? "";
        groupName = groupName?.Trim() ?? "";
        teacherRole = teacherRole?.Trim();
        if (!ValidOptions(courseShortName, includeTeachers, teacherRole) ||
            groupName.Length > 255 || long.TryParse(groupName, out _))
            return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelections.Messages.InvalidMoodleExportOptions"));

        var students = await TeachingTaskRosterQuery.ForTask(db, id)
            .OrderBy(x => x.StudentNumber).ThenBy(x => x.Id)
            .Select(x => x.StudentNumber)
            .ToListAsync(cancellationToken);
        var entries = students.Select(number => new Entry(number.Trim().ToLowerInvariant(), "student", [groupName])).ToList();
        if (includeTeachers && teacherRole is not null)
        {
            var teachers = await db.TeachingTaskTeachers.Where(x => x.TeachingTaskId == id)
                .OrderBy(x => x.Teacher!.TeacherNumber)
                .Select(x => x.Teacher!.TeacherNumber).ToListAsync(cancellationToken);
            entries.AddRange(teachers.Select(number => new Entry(number.Trim().ToLowerInvariant(), teacherRole, [groupName])));
        }
        if (entries.Any(x => x.Username.Length == 0) ||
            entries.Select(x => x.Username).Distinct(StringComparer.Ordinal).Count() != entries.Count)
            return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelections.Messages.InvalidMoodleUserCodes"));

        return Write(entries, 1, courseShortName, "Exports.FileNames.MoodleRoster", task.TaskNumber, cancellationToken);
    }

    public async Task<MoodleExportResult> ForCourseAsync(
        Guid courseId, Guid academicTermId, string courseShortName, bool includeTeachers,
        string? teacherRole, CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().Where(x => x.Id == courseId)
            .Select(x => new { x.Code, x.CollegeId, x.Nature }).FirstOrDefaultAsync(cancellationToken);
        if (course is null) return new MoodleExportResult.Missing();
        if (!TeachingTaskMaintenancePolicy.CanManage(currentUserDataScope.Current, course.CollegeId, course.Nature)) return new MoodleExportResult.Forbidden();
        courseShortName = courseShortName?.Trim() ?? "";
        teacherRole = teacherRole?.Trim();
        if (academicTermId == Guid.Empty || !ValidOptions(courseShortName, includeTeachers, teacherRole))
            return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelections.Messages.MoodleCourseAndRoleRequired"));
        var tasks = await db.TeachingTasks.AsNoTracking()
            .Where(x => x.CourseId == courseId && x.AcademicTermId == academicTermId && x.Status == TeachingTaskStatus.Published)
            .OrderBy(x => x.TaskNumber).Select(x => new { x.Id, x.TaskNumber }).ToListAsync(cancellationToken);
        if (tasks.Count == 0) return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelections.Messages.NoPublishedClasses"));

        var entries = new Dictionary<string, (Guid PersonId, string Role, HashSet<string> Groups)>(StringComparer.Ordinal);
        bool AddPerson(string number, Guid personId, string role, string group)
        {
            var username = number.Trim().ToLowerInvariant();
            if (username.Length == 0) return false;
            if (entries.TryGetValue(username, out var existing))
            {
                if (existing.PersonId != personId || existing.Role != role) return false;
                existing.Groups.Add(group);
            }
            else entries.Add(username, (personId, role, new HashSet<string>(StringComparer.Ordinal) { group }));
            return true;
        }
        var taskIds = tasks.Select(task => task.Id).ToArray();
        var rosterByTask = (await TeachingTaskRosterQuery.LoadForTasksAsync(db, taskIds, cancellationToken))
            .ToLookup(student => student.TeachingTaskId);
        var teachersByTask = includeTeachers
            ? (await db.TeachingTaskTeachers.AsNoTracking()
                .WhereIn(taskIds, teacher => teacher.TeachingTaskId)
                .Select(teacher => new { teacher.TeachingTaskId, teacher.Teacher!.Id, teacher.Teacher.TeacherNumber })
                .ToListAsync(cancellationToken)).ToLookup(teacher => teacher.TeachingTaskId)
            : null;
        foreach (var task in tasks)
        {
            // This is a persisted Moodle group identifier, independent of the request language.
            var group = SharedResourceText.GetDefault("CourseSelection.Export.MoodleGroup", task.TaskNumber);
            foreach (var student in rosterByTask[task.Id])
                if (!AddPerson(student.StudentNumber, student.StudentId, "student", group))
                    return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelections.Messages.MoodleUsernameConflict"));
            if (teachersByTask is not null && teacherRole is not null)
            {
                foreach (var teacher in teachersByTask[task.Id])
                    if (!AddPerson(teacher.TeacherNumber, teacher.Id, teacherRole, group))
                        return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelections.Messages.MoodleUsernameConflict"));
            }
        }
        if (entries.Count == 0) return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelections.Messages.EmptyRoster"));

        var rows = entries.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new Entry(x.Key, x.Value.Role, x.Value.Groups.Order(StringComparer.Ordinal).ToArray()));
        return Write(rows, entries.Values.Max(x => x.Groups.Count), courseShortName,
            "Exports.FileNames.MoodleCourseRoster", course.Code, cancellationToken);
    }

    private static bool ValidOptions(string course, bool includeTeachers, string? role) =>
        course.Length is > 0 and <= 255 &&
        (!includeTeachers || (role is { Length: > 0 and <= 100 } && !long.TryParse(role, out _)));

    private sealed record Entry(string Username, string Role, string[] Groups);

    // Reject unsafe cells instead of prefixing characters that would change Moodle identifiers.
    private static bool UnsafeCell(string value) =>
        value.AsSpan().TrimStart() is ['=' or '+' or '-' or '@', ..] || value.IndexOfAny(['\r', '\n', '\t']) >= 0;

    private static MoodleExportResult Write(
        IEnumerable<Entry> rows, int count, string course, string titleKey, string code, CancellationToken cancellationToken)
    {
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        if (UnsafeCell(course))
            return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelection.Export.UnsafeMoodleCell"));
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true) { NewLine = "\r\n" })
        {
            writer.Write("username");
            for (var i = 1; i <= count; i++) writer.Write($",course{i},role{i},group{i}");
            writer.WriteLine();
            var courseCell = Csv(course);
            foreach (var entry in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (UnsafeCell(entry.Username) || UnsafeCell(entry.Role) || entry.Groups.Any(UnsafeCell))
                    return new MoodleExportResult.Invalid(SharedResourceText.Get("CourseSelection.Export.UnsafeMoodleCell"));
                writer.Write(Csv(entry.Username));
                foreach (var group in entry.Groups)
                    writer.Write($",{courseCell},{Csv(entry.Role)},{Csv(group)}");
                for (var i = entry.Groups.Length; i < count; i++) writer.Write(",,,");
                writer.WriteLine();
            }
        }
        return new MoodleExportResult.Download(stream.ToArray(), titleKey, code);
    }
}
