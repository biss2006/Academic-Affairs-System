using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] PersonalCalendarSubscriptionStatements =
    [
        """
        ALTER TABLE "AspNetUsers"
        ADD COLUMN "CalendarSubscriptionStamp" TEXT NULL;
        """,
        """
        ALTER TABLE "AspNetUsers"
        ADD COLUMN "CalendarSubscriptionCreatedAt" TEXT NULL;
        """
    ];

    private static readonly string[] OfficialDocumentStatements =
    [
        """
        CREATE TABLE "OfficialDocuments" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_OfficialDocuments" PRIMARY KEY,
            "DocumentNumber" TEXT NOT NULL,
            "VerificationCodeHash" TEXT NOT NULL,
            "Type" INTEGER NOT NULL,
            "Status" INTEGER NOT NULL,
            "StudentId" TEXT NOT NULL,
            "IssuedByUserId" TEXT NOT NULL,
            "IssuedAt" TEXT NOT NULL,
            "Purpose" TEXT NULL,
            "SnapshotJson" TEXT NOT NULL,
            "PdfContent" BLOB NOT NULL,
            "PdfSha256" TEXT NOT NULL,
            "InvalidatedAt" TEXT NULL,
            "InvalidatedByUserId" TEXT NULL,
            "InvalidationReason" TEXT NULL,
            "ReissuedFromDocumentId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_OfficialDocuments_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_OfficialDocuments_AspNetUsers_IssuedByUserId"
                FOREIGN KEY ("IssuedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_OfficialDocuments_AspNetUsers_InvalidatedByUserId"
                FOREIGN KEY ("InvalidatedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_OfficialDocuments_ReissuedFromDocumentId"
                FOREIGN KEY ("ReissuedFromDocumentId") REFERENCES "OfficialDocuments" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE UNIQUE INDEX "IX_OfficialDocuments_DocumentNumber" ON "OfficialDocuments" ("DocumentNumber");""",
        """CREATE UNIQUE INDEX "IX_OfficialDocuments_VerificationCodeHash" ON "OfficialDocuments" ("VerificationCodeHash");""",
        """CREATE INDEX "IX_OfficialDocuments_StudentId_IssuedAt" ON "OfficialDocuments" ("StudentId", "IssuedAt");""",
        """CREATE INDEX "IX_OfficialDocuments_Status_IssuedAt" ON "OfficialDocuments" ("Status", "IssuedAt");""",
        """CREATE INDEX "IX_OfficialDocuments_IssuedByUserId" ON "OfficialDocuments" ("IssuedByUserId");""",
        """CREATE INDEX "IX_OfficialDocuments_InvalidatedByUserId" ON "OfficialDocuments" ("InvalidatedByUserId");""",
        """CREATE UNIQUE INDEX "IX_OfficialDocuments_ReissuedFromDocumentId" ON "OfficialDocuments" ("ReissuedFromDocumentId");""",
        """
        CREATE TABLE "OfficialDocumentDownloads" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_OfficialDocumentDownloads" PRIMARY KEY,
            "OfficialDocumentId" TEXT NOT NULL,
            "DownloadedByUserId" TEXT NOT NULL,
            "IpAddress" TEXT NULL,
            "UserAgent" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_OfficialDocumentDownloads_OfficialDocuments"
                FOREIGN KEY ("OfficialDocumentId") REFERENCES "OfficialDocuments" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_OfficialDocumentDownloads_AspNetUsers"
                FOREIGN KEY ("DownloadedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE INDEX "IX_OfficialDocumentDownloads_OfficialDocumentId_CreatedAt" ON "OfficialDocumentDownloads" ("OfficialDocumentId", "CreatedAt");""",
        """CREATE INDEX "IX_OfficialDocumentDownloads_DownloadedByUserId_CreatedAt" ON "OfficialDocumentDownloads" ("DownloadedByUserId", "CreatedAt");"""
    ];

    private static readonly string[] ClassroomReservationStatements =
    [
        """
        CREATE TABLE "ClassroomReservations" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ClassroomReservations" PRIMARY KEY,
            "ApplicantUserId" TEXT NOT NULL,
            "ApplicantName" TEXT NOT NULL,
            "ApplicantCollegeId" TEXT NOT NULL,
            "AcademicTermId" TEXT NOT NULL,
            "ClassroomId" TEXT NOT NULL,
            "ReservationDate" TEXT NOT NULL,
            "StartPeriod" INTEGER NOT NULL,
            "PeriodCount" INTEGER NOT NULL,
            "AttendeeCount" INTEGER NOT NULL,
            "Purpose" TEXT NOT NULL,
            "ContactPhone" TEXT NOT NULL,
            "Notes" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "ReviewedByUserId" TEXT NULL,
            "ReviewedAt" TEXT NULL,
            "ReviewComment" TEXT NULL,
            "CancelledAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ClassroomReservations_AspNetUsers_ApplicantUserId"
                FOREIGN KEY ("ApplicantUserId") REFERENCES "AspNetUsers" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ClassroomReservations_Colleges_ApplicantCollegeId"
                FOREIGN KEY ("ApplicantCollegeId") REFERENCES "Colleges" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ClassroomReservations_AcademicTerms_AcademicTermId"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ClassroomReservations_Classrooms_ClassroomId"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ClassroomReservations_AspNetUsers_ReviewedByUserId"
                FOREIGN KEY ("ReviewedByUserId") REFERENCES "AspNetUsers" ("Id")
                ON DELETE SET NULL
        );
        """,
        """
        CREATE INDEX "IX_ClassroomReservations_ApplicantUserId_Status_CreatedAt"
        ON "ClassroomReservations" ("ApplicantUserId", "Status", "CreatedAt");
        """,
        """
        CREATE INDEX "IX_ClassroomReservations_ApplicantCollegeId_Status_ReservationDate"
        ON "ClassroomReservations" (
            "ApplicantCollegeId",
            "Status",
            "ReservationDate"
        );
        """,
        """
        CREATE INDEX "IX_ClassroomReservations_ClassroomId_ReservationDate_Status_StartPeriod"
        ON "ClassroomReservations" (
            "ClassroomId",
            "ReservationDate",
            "Status",
            "StartPeriod"
        );
        """,
        """
        CREATE INDEX "IX_ClassroomReservations_AcademicTermId"
        ON "ClassroomReservations" ("AcademicTermId");
        """,
        """
        CREATE INDEX "IX_ClassroomReservations_ReviewedByUserId"
        ON "ClassroomReservations" ("ReviewedByUserId");
        """
    ];

    private static readonly string[] VenueDisplayAnnouncementStatements =
    [
        """
        CREATE TABLE "VenueDisplayAnnouncements" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_VenueDisplayAnnouncements" PRIMARY KEY,
            "Title" TEXT NOT NULL, "Content" TEXT NOT NULL, "Scope" INTEGER NOT NULL,
            "TargetId" TEXT NULL, "IsPublished" INTEGER NOT NULL, "IsPinned" INTEGER NOT NULL,
            "IsUrgent" INTEGER NOT NULL, "Priority" INTEGER NOT NULL,
            "StartsAt" TEXT NULL, "EndsAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL
        );
        """,
        "CREATE INDEX \"IX_VenueDisplayAnnouncements_IsPublished_StartsAt_EndsAt\" ON \"VenueDisplayAnnouncements\" (\"IsPublished\", \"StartsAt\", \"EndsAt\");",
        "CREATE INDEX \"IX_VenueDisplayAnnouncements_Scope_TargetId_IsPublished\" ON \"VenueDisplayAnnouncements\" (\"Scope\", \"TargetId\", \"IsPublished\");"
    ];
}
