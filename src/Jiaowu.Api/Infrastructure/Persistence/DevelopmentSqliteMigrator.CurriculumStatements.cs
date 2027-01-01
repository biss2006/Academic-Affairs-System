using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] PeopleAndCoursesStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "Teachers" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Teachers" PRIMARY KEY,
            "TeacherNumber" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Gender" INTEGER NOT NULL,
            "CollegeId" TEXT NOT NULL,
            "Title" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "HireDate" TEXT NULL,
            "IsExternal" INTEGER NOT NULL,
            "Phone" TEXT NULL,
            "Email" TEXT NULL,
            "Notes" TEXT NULL,
            "UserId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_Teachers_Colleges_CollegeId"
                FOREIGN KEY ("CollegeId") REFERENCES "Colleges" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_Teachers_AspNetUsers_UserId"
                FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE SET NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_Teachers_TeacherNumber"
            ON "Teachers" ("TeacherNumber");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Teachers_CollegeId_Status"
            ON "Teachers" ("CollegeId", "Status");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Teachers_UserId"
            ON "Teachers" ("UserId");
        """,
        """
        CREATE TABLE IF NOT EXISTS "Students" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Students" PRIMARY KEY,
            "StudentNumber" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Gender" INTEGER NOT NULL,
            "AdministrativeClassId" TEXT NOT NULL,
            "EnrollmentYear" INTEGER NOT NULL,
            "EnrollmentDate" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "DateOfBirth" TEXT NULL,
            "Phone" TEXT NULL,
            "Email" TEXT NULL,
            "Notes" TEXT NULL,
            "UserId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_Students_AdministrativeClasses_AdministrativeClassId"
                FOREIGN KEY ("AdministrativeClassId") REFERENCES "AdministrativeClasses" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_Students_AspNetUsers_UserId"
                FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE SET NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_Students_StudentNumber"
            ON "Students" ("StudentNumber");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Students_AdministrativeClassId_Status"
            ON "Students" ("AdministrativeClassId", "Status");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Students_EnrollmentYear"
            ON "Students" ("EnrollmentYear");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Students_UserId"
            ON "Students" ("UserId");
        """,
        """
        CREATE TABLE IF NOT EXISTS "Courses" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Courses" PRIMARY KEY,
            "CollegeId" TEXT NOT NULL,
            "EnglishName" TEXT NULL,
            "Credits" TEXT NOT NULL,
            "TotalHours" INTEGER NOT NULL,
            "LectureHours" INTEGER NOT NULL,
            "PracticeHours" INTEGER NOT NULL,
            "Nature" INTEGER NOT NULL,
            "AssessmentMethod" INTEGER NOT NULL,
            "Description" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            "Code" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "SortOrder" INTEGER NOT NULL,
            "IsEnabled" INTEGER NOT NULL,
            CONSTRAINT "FK_Courses_Colleges_CollegeId"
                FOREIGN KEY ("CollegeId") REFERENCES "Colleges" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_Courses_Code" ON "Courses" ("Code");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Courses_IsEnabled_SortOrder"
            ON "Courses" ("IsEnabled", "SortOrder");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Courses_CollegeId_Nature"
            ON "Courses" ("CollegeId", "Nature");
        """
    ];

    private static readonly string[] CurriculumPlansStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "CurriculumPlans" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CurriculumPlans" PRIMARY KEY,
            "MajorId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Version" TEXT NOT NULL,
            "EffectiveGrade" INTEGER NOT NULL,
            "TotalCredits" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "Description" TEXT NULL,
            "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CurriculumPlans_Majors_MajorId"
                FOREIGN KEY ("MajorId") REFERENCES "Majors" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CurriculumPlans_MajorId_EffectiveGrade_Version"
            ON "CurriculumPlans" ("MajorId", "EffectiveGrade", "Version");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_CurriculumPlans_Status_EffectiveGrade"
            ON "CurriculumPlans" ("Status", "EffectiveGrade");
        """,
        """
        CREATE TABLE IF NOT EXISTS "CurriculumModules" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CurriculumModules" PRIMARY KEY,
            "CurriculumPlanId" TEXT NOT NULL,
            "Code" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "RequiredCredits" TEXT NOT NULL,
            "SortOrder" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CurriculumModules_CurriculumPlans_CurriculumPlanId"
                FOREIGN KEY ("CurriculumPlanId") REFERENCES "CurriculumPlans" ("Id")
                ON DELETE CASCADE
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CurriculumModules_CurriculumPlanId_Code"
            ON "CurriculumModules" ("CurriculumPlanId", "Code");
        """,
        """
        CREATE TABLE IF NOT EXISTS "CurriculumCourses" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CurriculumCourses" PRIMARY KEY,
            "CurriculumModuleId" TEXT NOT NULL,
            "CourseId" TEXT NOT NULL,
            "RecommendedSemester" INTEGER NOT NULL,
            "Type" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CurriculumCourses_CurriculumModules_CurriculumModuleId"
                FOREIGN KEY ("CurriculumModuleId") REFERENCES "CurriculumModules" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_CurriculumCourses_Courses_CourseId"
                FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CurriculumCourses_CurriculumModuleId_CourseId"
            ON "CurriculumCourses" ("CurriculumModuleId", "CourseId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_CurriculumCourses_CourseId"
            ON "CurriculumCourses" ("CourseId");
        """
    ];

    private static readonly string[] TeachingTasksStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "TeachingTasks" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_TeachingTasks" PRIMARY KEY,
            "TaskNumber" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "AcademicTermId" TEXT NOT NULL,
            "CourseId" TEXT NOT NULL,
            "Capacity" INTEGER NOT NULL,
            "StartWeek" INTEGER NOT NULL,
            "EndWeek" INTEGER NOT NULL,
             "WeeklyHours" INTEGER NOT NULL,
             "SchedulingMode" INTEGER NOT NULL DEFAULT 1,
             "Status" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_TeachingTasks_AcademicTerms_AcademicTermId"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_TeachingTasks_Courses_CourseId"
                FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_TeachingTasks_TaskNumber"
            ON "TeachingTasks" ("TaskNumber");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_TeachingTasks_AcademicTermId_Status"
            ON "TeachingTasks" ("AcademicTermId", "Status");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_TeachingTasks_CourseId"
            ON "TeachingTasks" ("CourseId");
        """,
        """
        CREATE TABLE IF NOT EXISTS "TeachingTaskTeachers" (
            "TeachingTaskId" TEXT NOT NULL,
            "TeacherId" TEXT NOT NULL,
            "IsPrimary" INTEGER NOT NULL,
            CONSTRAINT "PK_TeachingTaskTeachers"
                PRIMARY KEY ("TeachingTaskId", "TeacherId"),
            CONSTRAINT "FK_TeachingTaskTeachers_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_TeachingTaskTeachers_Teachers_TeacherId"
                FOREIGN KEY ("TeacherId") REFERENCES "Teachers" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_TeachingTaskTeachers_TeacherId"
            ON "TeachingTaskTeachers" ("TeacherId");
        """,
        """
        CREATE TABLE IF NOT EXISTS "TeachingTaskClasses" (
            "TeachingTaskId" TEXT NOT NULL,
            "AdministrativeClassId" TEXT NOT NULL,
            CONSTRAINT "PK_TeachingTaskClasses"
                PRIMARY KEY ("TeachingTaskId", "AdministrativeClassId"),
            CONSTRAINT "FK_TeachingTaskClasses_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_TeachingTaskClasses_AdministrativeClasses_AdministrativeClassId"
                FOREIGN KEY ("AdministrativeClassId") REFERENCES "AdministrativeClasses" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_TeachingTaskClasses_AdministrativeClassId"
            ON "TeachingTaskClasses" ("AdministrativeClassId");
        """
    ];

    private static readonly string[] CourseCategoriesStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "CourseCategories" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseCategories" PRIMARY KEY,
            "Code" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "SortOrder" INTEGER NOT NULL,
            "IsEnabled" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CourseCategories_Code"
            ON "CourseCategories" ("Code");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_CourseCategories_IsEnabled_SortOrder"
            ON "CourseCategories" ("IsEnabled", "SortOrder");
        """,
        """
        ALTER TABLE "Courses" ADD COLUMN "CourseCategoryId" TEXT NULL;
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_Courses_CourseCategoryId"
            ON "Courses" ("CourseCategoryId");
        """
    ];

    private static readonly string[] AcademicPlanningPrerequisiteStatements =
    [
        """
        CREATE TABLE "CoursePrerequisites" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CoursePrerequisites" PRIMARY KEY,
            "CourseId" TEXT NOT NULL,
            "PrerequisiteCourseId" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CoursePrerequisites_Courses_CourseId"
                FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_CoursePrerequisites_Courses_PrerequisiteCourseId"
                FOREIGN KEY ("PrerequisiteCourseId") REFERENCES "Courses" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_CoursePrerequisites_CourseId_PrerequisiteCourseId"
        ON "CoursePrerequisites" ("CourseId", "PrerequisiteCourseId");
        """,
        """
        CREATE INDEX "IX_CoursePrerequisites_PrerequisiteCourseId"
        ON "CoursePrerequisites" ("PrerequisiteCourseId");
        """
    ];

    private static readonly string[] ReusableCourseGroupsStatements =
    [
        """
        CREATE TABLE "CourseGroups" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseGroups" PRIMARY KEY,
            "Code" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Description" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_CourseGroups_Code" ON "CourseGroups" ("Code");
        """,
        """
        CREATE TABLE "CourseGroupCourses" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseGroupCourses" PRIMARY KEY,
            "CourseGroupId" TEXT NOT NULL,
            "CourseId" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CourseGroupCourses_CourseGroups_CourseGroupId"
                FOREIGN KEY ("CourseGroupId") REFERENCES "CourseGroups" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_CourseGroupCourses_Courses_CourseId"
                FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_CourseGroupCourses_CourseGroupId_CourseId"
        ON "CourseGroupCourses" ("CourseGroupId", "CourseId");
        """,
        """
        CREATE INDEX "IX_CourseGroupCourses_CourseId" ON "CourseGroupCourses" ("CourseId");
        """
    ];
}
