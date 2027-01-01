using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Excel;
using static Jiaowu.Api.Infrastructure.Excel.ExcelRowParser;

namespace Jiaowu.Api.Modules.Personnel.Application.Commands;

internal sealed partial class PersonnelImportCommands
{
    private async Task<ExcelImportResult> ImportTeachersAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Teachers.ToDictionaryAsync(x => x.TeacherNumber,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var colleges = await db.Colleges.AsNoTracking().ToDictionaryAsync(x => x.Code,
            StringComparer.OrdinalIgnoreCase, cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var number = Required(row, "工号", errors);
            var name = Required(row, "姓名", errors);
            var collegeCode = Required(row, "学院编码", errors);
            var gender = ParseGender(row, errors);
            var status = ParseTeacherStatus(row, errors);
            var hireDate = ParseDate(row, "入职日期", false, errors);
            var isExternal = ParseTeacherType(row, errors);
            if (number is null || name is null || collegeCode is null ||
                gender is null || status is null || isExternal is null) continue;
            if (!colleges.TryGetValue(collegeCode, out var college))
            {
                errors.Add(SharedResourceText.Get("ExcelImport.Row.CollegeCodeNotFound", row.RowNumber, collegeCode));
                continue;
            }
            if (!CanAccessCollege(college.Id))
            {
                errors.Add(SharedResourceText.Get("Personnel.Import.TeacherCollegeOutsideScope", row.RowNumber, college.Name));
                continue;
            }
            var entity = existing.GetValueOrDefault(number);
            if (entity is not null && !CanAccessCollege(entity.CollegeId))
            {
                errors.Add(SharedResourceText.Get("Personnel.Import.EmployeeNumberOutsideScope", row.RowNumber, number));
                continue;
            }
            if (entity is null)
            {
                entity = new Teacher
                {
                    TeacherNumber = number,
                    Name = name,
                    CollegeId = college.Id
                };
                db.Teachers.Add(entity);
                existing[number] = entity;
                created++;
            }
            else updated++;
            if (entity.IsArchived)
            {
                errors.Add(SharedResourceText.Get("ExcelImport.Row.RestoreArchivedBeforeUpdate", row.RowNumber));
                continue;
            }
            entity.Name = name;
            entity.Gender = gender.Value;
            entity.CollegeId = college.Id;
            entity.Title = Optional(row, "职称");
            entity.Status = status.Value;
            entity.HireDate = hireDate;
            entity.IsExternal = isExternal.Value;
            entity.Phone = Optional(row, "联系电话");
            entity.Email = Optional(row, "电子邮箱");
            entity.Notes = Optional(row, "备注");
        }
        return new(created, updated, rows.Count);
    }

    private async Task<ExcelImportResult> ImportStudentsAsync(
        IReadOnlyList<ExcelRow> rows,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        var existing = await db.Students.Include(x => x.AdministrativeClass)
            .ThenInclude(x => x!.Major)
            .ToDictionaryAsync(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase,
                cancellationToken);
        var classes = await db.AdministrativeClasses.AsNoTracking().Include(x => x.Major)
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase,
                cancellationToken);
        var created = 0;
        var updated = 0;
        foreach (var row in rows)
        {
            var number = Required(row, "学号", errors);
            var name = Required(row, "姓名", errors);
            var classCode = Required(row, "行政班编码", errors);
            var gender = ParseGender(row, errors);
            var enrollmentYear = ParseInt(row, "入学年级", 2000, 2200, errors);
            var enrollmentDate = ParseDate(row, "入学日期", true, errors);
            var status = ParseStudentStatus(row, errors);
            var dateOfBirth = ParseDate(row, "出生日期", false, errors);
            if (number is null || name is null || classCode is null || gender is null ||
                enrollmentYear is null || enrollmentDate is null || status is null) continue;
            if (!classes.TryGetValue(classCode, out var targetClass))
            {
                errors.Add(SharedResourceText.Get("Personnel.Import.ClassCodeNotFound", row.RowNumber, classCode));
                continue;
            }
            var collegeId = targetClass.Major!.CollegeId;
            if (!CanAccessCollege(collegeId))
            {
                errors.Add(SharedResourceText.Get("Personnel.Import.StudentClassOutsideScope", row.RowNumber, targetClass.Name));
                continue;
            }
            var entity = existing.GetValueOrDefault(number);
            if (entity is not null &&
                !CanAccessCollege(entity.AdministrativeClass!.Major!.CollegeId))
            {
                errors.Add(SharedResourceText.Get("Personnel.Import.StudentNumberOutsideScope", row.RowNumber, number));
                continue;
            }
            if (entity is not null && (entity.Status != status.Value || entity.AdministrativeClassId != targetClass.Id))
            {
                errors.Add(SharedResourceText.Get("Personnel.Import.StudentRecordChangeRestricted", row.RowNumber));
                continue;
            }
            if (entity is null)
            {
                entity = new Student
                {
                    StudentNumber = number,
                    Name = name,
                    AdministrativeClassId = targetClass.Id,
                    EnrollmentDate = enrollmentDate.Value
                };
                db.Students.Add(entity);
                existing[number] = entity;
                created++;
            }
            else updated++;
            if (entity.IsArchived)
            {
                errors.Add(SharedResourceText.Get("ExcelImport.Row.RestoreArchivedBeforeUpdate", row.RowNumber));
                continue;
            }
            entity.Name = name;
            entity.Gender = gender.Value;
            entity.AdministrativeClassId = targetClass.Id;
            entity.EnrollmentYear = enrollmentYear.Value;
            entity.EnrollmentDate = enrollmentDate.Value;
            entity.Status = status.Value;
            entity.DateOfBirth = dateOfBirth;
            entity.EnglishName = Optional(row, "英文姓名");
            entity.IdCardNumber = Optional(row, "证件号码");
            entity.Nationality = Optional(row, "国籍");
            entity.Ethnicity = Optional(row, "民族");
            entity.PoliticalStatus = Optional(row, "政治面貌");
            entity.NativePlace = Optional(row, "籍贯");
            entity.HouseholdAddress = Optional(row, "户籍地址");
            entity.CurrentAddress = Optional(row, "现居住地址");
            entity.PostalCode = Optional(row, "邮政编码");
            entity.Phone = Optional(row, "联系电话");
            entity.Email = Optional(row, "电子邮箱");
            entity.Qq = Optional(row, "QQ");
            entity.WeChat = Optional(row, "微信");
            entity.EmergencyContactName = Optional(row, "紧急联系人");
            entity.EmergencyContactRelationship = Optional(row, "与本人关系");
            entity.EmergencyContactPhone = Optional(row, "紧急联系电话");
            entity.SpecialTags = Optional(row, "特殊标记");
            entity.SpecialNeeds = Optional(row, "特殊情况说明");
            entity.Biography = Optional(row, "个人简介");
            entity.Notes = Optional(row, "备注");
        }
        return new(created, updated, rows.Count);
    }
}
