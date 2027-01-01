using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] CampusRegistrationPaymentStatements =
    [
        """CREATE TABLE "CampusRegistrationProjects" ("Id" TEXT NOT NULL CONSTRAINT "PK_CampusRegistrationProjects" PRIMARY KEY, "Code" TEXT NOT NULL, "Name" TEXT NOT NULL, "Description" TEXT NULL, "CollegeId" TEXT NULL, "RegistrationStartsAt" TEXT NOT NULL, "RegistrationEndsAt" TEXT NOT NULL, "Capacity" INTEGER NOT NULL, "FeeAmount" TEXT NOT NULL, "RequiresReview" INTEGER NOT NULL, "Status" INTEGER NOT NULL, "ContactName" TEXT NULL, "ContactPhone" TEXT NULL, "Notes" TEXT NULL, "CreatedByUserId" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CampusRegistrationProjects_Colleges_CollegeId" FOREIGN KEY ("CollegeId") REFERENCES "Colleges" ("Id") ON DELETE SET NULL, CONSTRAINT "FK_CampusRegistrationProjects_AspNetUsers_CreatedByUserId" FOREIGN KEY ("CreatedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT);""",
        """CREATE TABLE "CampusRegistrationApplications" ("Id" TEXT NOT NULL CONSTRAINT "PK_CampusRegistrationApplications" PRIMARY KEY, "ProjectId" TEXT NOT NULL, "StudentId" TEXT NOT NULL, "Status" INTEGER NOT NULL, "ApplicantNote" TEXT NULL, "ReviewedByUserId" TEXT NULL, "ReviewedAt" TEXT NULL, "ReviewComment" TEXT NULL, "ConfirmedAt" TEXT NULL, "CancelledAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CampusRegistrationApplications_ProjectId" FOREIGN KEY ("ProjectId") REFERENCES "CampusRegistrationProjects" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_CampusRegistrationApplications_StudentId" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_CampusRegistrationApplications_ReviewedByUserId" FOREIGN KEY ("ReviewedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE SET NULL);""",
        """CREATE TABLE "CampusPaymentOrders" ("Id" TEXT NOT NULL CONSTRAINT "PK_CampusPaymentOrders" PRIMARY KEY, "ApplicationId" TEXT NOT NULL, "OrderNumber" TEXT NOT NULL, "Amount" TEXT NOT NULL, "PaymentMethod" INTEGER NOT NULL, "Status" INTEGER NOT NULL, "ConfirmedByUserId" TEXT NULL, "ConfirmedAt" TEXT NULL, "ReferenceNumber" TEXT NULL, "Note" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CampusPaymentOrders_ApplicationId" FOREIGN KEY ("ApplicationId") REFERENCES "CampusRegistrationApplications" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_CampusPaymentOrders_ConfirmedByUserId" FOREIGN KEY ("ConfirmedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE SET NULL);""",
        "CREATE UNIQUE INDEX \"IX_CampusRegistrationProjects_Code\" ON \"CampusRegistrationProjects\" (\"Code\");",
        "CREATE INDEX \"IX_CampusRegistrationProjects_CollegeId_Status_RegistrationEndsAt\" ON \"CampusRegistrationProjects\" (\"CollegeId\", \"Status\", \"RegistrationEndsAt\");",
        "CREATE UNIQUE INDEX \"IX_CampusRegistrationApplications_ProjectId_StudentId\" ON \"CampusRegistrationApplications\" (\"ProjectId\", \"StudentId\");",
        "CREATE INDEX \"IX_CampusRegistrationApplications_ProjectId_Status_CreatedAt\" ON \"CampusRegistrationApplications\" (\"ProjectId\", \"Status\", \"CreatedAt\");",
        "CREATE UNIQUE INDEX \"IX_CampusPaymentOrders_ApplicationId\" ON \"CampusPaymentOrders\" (\"ApplicationId\");",
        "CREATE UNIQUE INDEX \"IX_CampusPaymentOrders_OrderNumber\" ON \"CampusPaymentOrders\" (\"OrderNumber\");",
        "CREATE INDEX \"IX_CampusPaymentOrders_Status_CreatedAt\" ON \"CampusPaymentOrders\" (\"Status\", \"CreatedAt\");"
    ];

    private static readonly string[] CampusWalletBalanceStatements =
    [
        """CREATE TABLE "CampusWalletAccounts" ("Id" TEXT NOT NULL CONSTRAINT "PK_CampusWalletAccounts" PRIMARY KEY, "StudentId" TEXT NOT NULL, "Balance" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CampusWalletAccounts_StudentId" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT);""",
        """CREATE TABLE "CampusWalletTransactions" ("Id" TEXT NOT NULL CONSTRAINT "PK_CampusWalletTransactions" PRIMARY KEY, "WalletAccountId" TEXT NOT NULL, "Amount" TEXT NOT NULL, "BalanceAfter" TEXT NOT NULL, "Type" INTEGER NOT NULL, "Reason" TEXT NOT NULL, "PaymentOrderId" TEXT NULL, "OperatedByUserId" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CampusWalletTransactions_WalletAccountId" FOREIGN KEY ("WalletAccountId") REFERENCES "CampusWalletAccounts" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_CampusWalletTransactions_PaymentOrderId" FOREIGN KEY ("PaymentOrderId") REFERENCES "CampusPaymentOrders" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_CampusWalletTransactions_OperatedByUserId" FOREIGN KEY ("OperatedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE SET NULL);""",
        "CREATE UNIQUE INDEX \"IX_CampusWalletAccounts_StudentId\" ON \"CampusWalletAccounts\" (\"StudentId\");",
        "CREATE INDEX \"IX_CampusWalletTransactions_WalletAccountId_CreatedAt\" ON \"CampusWalletTransactions\" (\"WalletAccountId\", \"CreatedAt\");",
        "CREATE UNIQUE INDEX \"IX_CampusWalletTransactions_PaymentOrderId\" ON \"CampusWalletTransactions\" (\"PaymentOrderId\");"
    ];

    private static readonly string[] TuitionBillingStatements =
    [
        """CREATE TABLE "TuitionTermSettings" ("Id" TEXT NOT NULL PRIMARY KEY,"AcademicTermId" TEXT NOT NULL,"CreditUnitPrice" TEXT NOT NULL,"Status" INTEGER NOT NULL,"CreditsLockedAt" TEXT NULL,"CreditsLockedByUserId" TEXT NULL,"CreatedAt" TEXT NOT NULL,"UpdatedAt" TEXT NOT NULL, FOREIGN KEY("AcademicTermId") REFERENCES "AcademicTerms"("Id") ON DELETE RESTRICT);""",
        """CREATE TABLE "TuitionBills" ("Id" TEXT NOT NULL PRIMARY KEY,"AcademicTermId" TEXT NOT NULL,"StudentId" TEXT NOT NULL,"BaseTuition" TEXT NOT NULL,"AccommodationFee" TEXT NOT NULL,"CreditCount" TEXT NOT NULL,"CreditFee" TEXT NOT NULL,"ReconciliationAdjustment" TEXT NOT NULL,"BasePaid" TEXT NOT NULL,"AccommodationPaid" TEXT NOT NULL,"CreditPaid" TEXT NOT NULL,"AdjustmentPaid" TEXT NOT NULL,"CreatedAt" TEXT NOT NULL,"UpdatedAt" TEXT NOT NULL, FOREIGN KEY("AcademicTermId") REFERENCES "AcademicTerms"("Id") ON DELETE RESTRICT, FOREIGN KEY("StudentId") REFERENCES "Students"("Id") ON DELETE RESTRICT);""",
        """CREATE TABLE "TuitionPayments" ("Id" TEXT NOT NULL PRIMARY KEY,"TuitionBillId" TEXT NOT NULL,"Item" INTEGER NOT NULL,"Amount" TEXT NOT NULL,"Method" INTEGER NOT NULL,"ReferenceNumber" TEXT NULL,"ConfirmedByUserId" TEXT NOT NULL,"ConfirmedAt" TEXT NOT NULL,"CreatedAt" TEXT NOT NULL,"UpdatedAt" TEXT NOT NULL, FOREIGN KEY("TuitionBillId") REFERENCES "TuitionBills"("Id") ON DELETE CASCADE);""",
        "CREATE UNIQUE INDEX \"IX_TuitionTermSettings_AcademicTermId\" ON \"TuitionTermSettings\" (\"AcademicTermId\");",
        "CREATE UNIQUE INDEX \"IX_TuitionBills_AcademicTermId_StudentId\" ON \"TuitionBills\" (\"AcademicTermId\",\"StudentId\");",
        "CREATE INDEX \"IX_TuitionPayments_TuitionBillId_Item_CreatedAt\" ON \"TuitionPayments\" (\"TuitionBillId\",\"Item\",\"CreatedAt\");"
    ];

    private static readonly string[] PhysicalFitnessStatements =
    [
        """CREATE TABLE IF NOT EXISTS "PhysicalTestBatches" ("Id" TEXT NOT NULL CONSTRAINT "PK_PhysicalTestBatches" PRIMARY KEY, "Name" TEXT NOT NULL, "AcademicYear" TEXT NOT NULL, "TestDate" TEXT NOT NULL, "StandardVersion" TEXT NOT NULL, "Status" INTEGER NOT NULL, "PublicationCount" INTEGER NOT NULL, "PublishedAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);""",
        """CREATE INDEX IF NOT EXISTS "IX_PhysicalTestBatches_AcademicYear_TestDate" ON "PhysicalTestBatches" ("AcademicYear", "TestDate");""",
        """CREATE TABLE IF NOT EXISTS "PhysicalTestRecords" ("Id" TEXT NOT NULL CONSTRAINT "PK_PhysicalTestRecords" PRIMARY KEY, "PhysicalTestBatchId" TEXT NOT NULL, "StudentId" TEXT NOT NULL, "GradeLevel" INTEGER NOT NULL, "Status" INTEGER NOT NULL, "SpecialReason" TEXT NULL, "StandardScore" TEXT NULL, "BonusScore" TEXT NULL, "TotalScore" TEXT NULL, "Grade" INTEGER NULL, "CalculatedAt" TEXT NULL, "Notes" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_PhysicalTestRecords_PhysicalTestBatches_PhysicalTestBatchId" FOREIGN KEY ("PhysicalTestBatchId") REFERENCES "PhysicalTestBatches" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_PhysicalTestRecords_Students_StudentId" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PhysicalTestRecords_PhysicalTestBatchId_StudentId" ON "PhysicalTestRecords" ("PhysicalTestBatchId", "StudentId");""",
        """CREATE INDEX IF NOT EXISTS "IX_PhysicalTestRecords_StudentId_PhysicalTestBatchId" ON "PhysicalTestRecords" ("StudentId", "PhysicalTestBatchId");""",
        """CREATE TABLE IF NOT EXISTS "PhysicalTestItemResults" ("Id" TEXT NOT NULL CONSTRAINT "PK_PhysicalTestItemResults" PRIMARY KEY, "PhysicalTestRecordId" TEXT NOT NULL, "ItemCode" INTEGER NOT NULL, "Value" TEXT NOT NULL, "Unit" TEXT NOT NULL, "Score" TEXT NULL, "BonusScore" TEXT NOT NULL, "Weight" TEXT NOT NULL, "WeightedScore" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_PhysicalTestItemResults_PhysicalTestRecords_PhysicalTestRecordId" FOREIGN KEY ("PhysicalTestRecordId") REFERENCES "PhysicalTestRecords" ("Id") ON DELETE CASCADE);""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PhysicalTestItemResults_PhysicalTestRecordId_ItemCode" ON "PhysicalTestItemResults" ("PhysicalTestRecordId", "ItemCode");"""
    ];
}
