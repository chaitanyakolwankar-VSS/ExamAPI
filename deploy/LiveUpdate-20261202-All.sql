/*
  GradeSphere LIVE update 2026-12-02 - ONE script for everything since staff letters. Run ONCE in SSMS on GradeSphereApp
  with the API app pool stopped (before or after copying the 1805 zips). Safe to run again: every part checks
  __EFMigrationsHistory / existing rows and skips what is already done, so it does not matter which earlier scripts
  were or were not run.
  Parts, in order:
    1. Billing (staff billing claims, price sets, OTP, indexes)                      - was LiveUpdate-Billing.sql
    2. Exam applications (fees, applications, payments, form wording, screen rights) - was LiveUpdate-ExamApplications.sql
    3. Nitesh's billing price-set rules + ordinance grace fields (columns only)       - was LiveUpdate-20261201.sql
    4. Ordinance rules: NEP - R-24 @ tiers + O.5042-A off, and Regular / KT / Re-Exam
       rule sets for every pattern                                                   - was LiveUpdate-20261202-Ordinances.sql
  Each part prints/returns its own check at the end. If a part stops with "Nothing was changed", read its message.
*/
GO
/* ======================================== PART 1: BILLING ======================================== */
/*
  GradeSphere LIVE update: staff billing (Billing screen, rate sets, staff claims by emailed link). Run ONCE in SSMS on
  the database GradeSphereApp, AFTER LiveUpdate-StaffLetters.sql, after stopping the API app pool and before copying the
  new API files. Safe to run again: every migration checks __EFMigrationsHistory and is skipped when already done.
  Adds 5 migrations (AddStaffBillingAndPriceSets, AddProjectOralAndMeRemuneration, AddBillingOtpAndProjectOralFields,
  RemoveLeaveFieldsFromStaffBillingClaim, AddBillingClaimIndexes): new billing tables only; nothing existing is changed
  or removed. Then adds the Billing screen to the permission catalog.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
IF DB_NAME() <> N'GradeSphereApp'
BEGIN
    RAISERROR(N'Wrong database: select GradeSphereApp and run again. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO
IF NOT EXISTS (SELECT 1 FROM __EFMigrationsHistory WHERE MigrationId = N'20261102041225_AddHallTicketInstructions')
BEGIN
    RAISERROR(N'Run LiveUpdate-StaffLetters.sql first (staff letters are not on this database yet). Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104050836_AddStaffBillingAndPriceSets'
)
BEGIN
    CREATE TABLE [BillingPriceSet] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [Name] nvarchar(150) NOT NULL,
        [Description] nvarchar(500) NULL,
        [IsDefault] bit NOT NULL,
        [ShowPricingToStaff] bit NOT NULL,
        [SeniorSupRate] decimal(10,2) NOT NULL,
        [JuniorSupRate] decimal(10,2) NOT NULL,
        [TheoryAssessmentRate] decimal(10,2) NOT NULL,
        [ModerationRate] decimal(10,2) NOT NULL,
        [TwRate] decimal(10,2) NOT NULL,
        [PracticalRate] decimal(10,2) NOT NULL,
        [OralRate] decimal(10,2) NOT NULL,
        [OwpRate] decimal(10,2) NOT NULL,
        [TtRate] decimal(10,2) NOT NULL,
        [TravelAllowanceRate] decimal(10,2) NOT NULL,
        [CapAllowanceRate] decimal(10,2) NOT NULL,
        [CreatedBy] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetime2 NULL,
        CONSTRAINT [PK_BillingPriceSet] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104050836_AddStaffBillingAndPriceSets'
)
BEGIN
    CREATE TABLE [StaffBillingClaim] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [Token] nvarchar(100) NOT NULL,
        [DutyChartId] uniqueidentifier NULL,
        [StaffId] uniqueidentifier NULL,
        [PriceSetId] uniqueidentifier NULL,
        [AYID] uniqueidentifier NULL,
        [SessionName] nvarchar(150) NOT NULL,
        [StaffName] nvarchar(200) NOT NULL,
        [EmployeeCode] nvarchar(50) NOT NULL,
        [Department] nvarchar(100) NOT NULL,
        [Designation] nvarchar(100) NOT NULL,
        [Email] nvarchar(150) NOT NULL,
        [Phone] nvarchar(30) NULL,
        [RoleType] nvarchar(30) NOT NULL,
        [IsExternal] bit NOT NULL,
        [VisitingCollegeName] nvarchar(200) NULL,
        [City] nvarchar(100) NULL,
        [LeaveDays] int NOT NULL,
        [LeaveDatesAndReason] nvarchar(500) NULL,
        [AssignedSeniorSupDays] int NOT NULL,
        [AttendedSeniorSupDays] int NOT NULL,
        [SeniorSupRate] decimal(10,2) NOT NULL,
        [AssignedSeniorSupDates] nvarchar(200) NULL,
        [AssignedJuniorSupDays] int NOT NULL,
        [AttendedJuniorSupDays] int NOT NULL,
        [JuniorSupRate] decimal(10,2) NOT NULL,
        [AssignedJuniorSupDates] nvarchar(200) NULL,
        [TravelDays] int NOT NULL,
        [TravelRate] decimal(10,2) NOT NULL,
        [TravelDates] nvarchar(200) NULL,
        [CapDays] int NOT NULL,
        [CapRate] decimal(10,2) NOT NULL,
        [OtherAmount] decimal(10,2) NOT NULL,
        [OtherDescription] nvarchar(500) NULL,
        [BankAccNo] nvarchar(50) NOT NULL,
        [BankName] nvarchar(100) NOT NULL,
        [IfscCode] nvarchar(30) NOT NULL,
        [GrandTotal] decimal(10,2) NOT NULL,
        [AmountInWords] nvarchar(300) NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [SavedBillNo] nvarchar(50) NULL,
        [SentAt] datetime2 NULL,
        [SubmittedAt] datetime2 NULL,
        [ApprovedAt] datetime2 NULL,
        [ApprovedBy] nvarchar(100) NULL,
        [Remarks] nvarchar(500) NULL,
        [AdminRemarks] nvarchar(500) NULL,
        [CreatedBy] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetime2 NULL,
        CONSTRAINT [PK_StaffBillingClaim] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104050836_AddStaffBillingAndPriceSets'
)
BEGIN
    CREATE TABLE [StaffBillItem] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [SubjectName] nvarchar(150) NOT NULL,
        [Semester] nvarchar(30) NOT NULL,
        [TheoryCount] int NOT NULL,
        [TheoryRate] decimal(10,2) NOT NULL,
        [TwCount] int NOT NULL,
        [TwRate] decimal(10,2) NOT NULL,
        [PracticalCount] int NOT NULL,
        [PracticalRate] decimal(10,2) NOT NULL,
        [OralCount] int NOT NULL,
        [OralRate] decimal(10,2) NOT NULL,
        [OwpCount] int NOT NULL,
        [OwpRate] decimal(10,2) NOT NULL,
        [TtCount] int NOT NULL,
        [TtRate] decimal(10,2) NOT NULL,
        [ItemSubtotal] decimal(10,2) NOT NULL,
        [CreatedBy] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetime2 NULL,
        CONSTRAINT [PK_StaffBillItem] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffBillItem_StaffBillingClaim_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [StaffBillingClaim] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104050836_AddStaffBillingAndPriceSets'
)
BEGIN
    CREATE INDEX [IX_StaffBillItem_ClaimId] ON [StaffBillItem] ([ClaimId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104050836_AddStaffBillingAndPriceSets'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261104050836_AddStaffBillingAndPriceSets', N'9.0.2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104055945_AddProjectOralAndMeRemuneration'
)
BEGIN
    ALTER TABLE [StaffBillItem] ADD [MeCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104055945_AddProjectOralAndMeRemuneration'
)
BEGIN
    ALTER TABLE [StaffBillItem] ADD [MeRate] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104055945_AddProjectOralAndMeRemuneration'
)
BEGIN
    ALTER TABLE [StaffBillItem] ADD [ProjectOralCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104055945_AddProjectOralAndMeRemuneration'
)
BEGIN
    ALTER TABLE [StaffBillItem] ADD [ProjectOralRate] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104055945_AddProjectOralAndMeRemuneration'
)
BEGIN
    ALTER TABLE [BillingPriceSet] ADD [MeRate] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104055945_AddProjectOralAndMeRemuneration'
)
BEGIN
    ALTER TABLE [BillingPriceSet] ADD [ProjectOralRate] decimal(10,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261104055945_AddProjectOralAndMeRemuneration'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261104055945_AddProjectOralAndMeRemuneration', N'9.0.2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105051440_AddBillingOtpAndProjectOralFields'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [OtpCodeHash] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105051440_AddBillingOtpAndProjectOralFields'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [OtpExpiresAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105051440_AddBillingOtpAndProjectOralFields'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [OtpSentAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105051440_AddBillingOtpAndProjectOralFields'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [OtpAttempts] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105051440_AddBillingOtpAndProjectOralFields'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [OtpVerifiedAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105051440_AddBillingOtpAndProjectOralFields'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_StaffBillingClaim_Token] ON [StaffBillingClaim] ([Token]) WHERE [Token] <> N''''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261105051440_AddBillingOtpAndProjectOralFields'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261105051440_AddBillingOtpAndProjectOralFields', N'9.0.2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261109070000_RemoveLeaveFieldsFromStaffBillingClaim'
)
BEGIN
    DECLARE @var sysname;
    SELECT @var = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[StaffBillingClaim]') AND [c].[name] = N'LeaveDays');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [StaffBillingClaim] DROP CONSTRAINT [' + @var + '];');
    ALTER TABLE [StaffBillingClaim] DROP COLUMN [LeaveDays];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261109070000_RemoveLeaveFieldsFromStaffBillingClaim'
)
BEGIN
    DECLARE @var1 sysname;
    SELECT @var1 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[StaffBillingClaim]') AND [c].[name] = N'LeaveDatesAndReason');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [StaffBillingClaim] DROP CONSTRAINT [' + @var1 + '];');
    ALTER TABLE [StaffBillingClaim] DROP COLUMN [LeaveDatesAndReason];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261109070000_RemoveLeaveFieldsFromStaffBillingClaim'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261109070000_RemoveLeaveFieldsFromStaffBillingClaim', N'9.0.2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126053937_AddBillingClaimIndexes'
)
BEGIN
    CREATE INDEX [IX_StaffBillingClaim_DutyChartId_StaffId] ON [StaffBillingClaim] ([DutyChartId], [StaffId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126053937_AddBillingClaimIndexes'
)
BEGIN
    DROP INDEX [IX_StaffBillingClaim_Token] ON [StaffBillingClaim];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126053937_AddBillingClaimIndexes'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_StaffBillingClaim_Token] ON [StaffBillingClaim] ([Token]) WHERE [Token] IS NOT NULL AND [Token] <> ''''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126053937_AddBillingClaimIndexes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261126053937_AddBillingClaimIndexes', N'9.0.2');
END;

COMMIT;
GO



GO
-- The Billing screen in the permission catalog (so college admins can tick it for staff roles on Role Master).
SET QUOTED_IDENTIFIER ON;
INSERT Permission (PermissionId, PermissionFormName, PermissionModuleName, CreatedAt, IsDeleted)
SELECT NEWID(), N'Billing', N'Staff Admin', SYSUTCDATETIME(), 0
WHERE NOT EXISTS (SELECT 1 FROM Permission p WHERE p.IsDeleted = 0 AND p.PermissionFormName IN (N'Billing', N'Exam Billing', N'Remuneration'));
SELECT PermissionModuleName, PermissionFormName FROM Permission WHERE IsDeleted = 0 AND PermissionModuleName = N'Staff Admin' ORDER BY PermissionFormName;
SELECT MigrationId FROM __EFMigrationsHistory WHERE MigrationId >= N'20261104' ORDER BY MigrationId;
GO
SET NOEXEC OFF;
GO
GO
/* ======================================== PART 2: EXAM APPLICATIONS ======================================== */
/*
  GradeSphere LIVE update: student exam applications (ATKT / Re-Exam / Revaluation: fees, apply and pay by link,
  automatic registration, fee report) and payment gateway accounts. Run ONCE in SSMS on the database GradeSphereApp,
  AFTER LiveUpdate-Billing.sql, after stopping the API app pool and before copying the new API files. Safe to run
  again: the migration checks __EFMigrationsHistory and is skipped when already done.
  Adds 2 migrations (AddExamApplicationsAndPayments, AddExamFormWording): 7 new tables (ExamFeeSetup, ExamFeeCategoryRate, ExamApplication,
  ExamApplicationSubject, PaymentOrder, PaymentAccount, ReceiptCounter), new nullable columns TaskBatch.Pattern and
  CollegeSettings.ExamFormDeclaration / ExamFormNote (the application form wording; empty = built-in text) and
  ExamApplication.DeclaredAt, and
  renames the reserved student-link type ATKT_PAYMENT to "Apply for exam" (open until the closing date). Nothing
  existing is removed. Then adds the Exam Fees and Exam Applications screens to the permission catalog.
  Online payment stays off until a gateway account is saved on the Platform page (T-79).
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
IF DB_NAME() <> N'GradeSphereApp'
BEGIN
    RAISERROR(N'Wrong database: select GradeSphereApp and run again. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO
IF NOT EXISTS (SELECT 1 FROM __EFMigrationsHistory WHERE MigrationId = N'20261126053937_AddBillingClaimIndexes')
BEGIN
    RAISERROR(N'Run LiveUpdate-Billing.sql first (billing is not on this database yet). Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    ALTER TABLE [TaskBatch] ADD [Pattern] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE TABLE [ExamApplication] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [StdMstId] uniqueidentifier NOT NULL,
        [TargetExamId] uniqueidentifier NOT NULL,
        [SourceExamId] uniqueidentifier NULL,
        [SemesterId] nvarchar(50) NULL,
        [Pattern] nvarchar(50) NULL,
        [TaskLinkId] uniqueidentifier NULL,
        [Kind] nvarchar(10) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [AmountDue] decimal(10,2) NOT NULL,
        [FeeBreakdownJson] nvarchar(2000) NULL,
        [ReceiptNo] nvarchar(40) NULL,
        [PaidAt] datetime2 NULL,
        [PaidVia] nvarchar(10) NULL,
        [PaymentReference] nvarchar(100) NULL,
        [AssignedAt] datetime2 NULL,
        [AssignError] nvarchar(1000) NULL,
        [Note] nvarchar(1000) NULL,
        [PaidTwice] bit NOT NULL,
        [ConcurrencyStamp] uniqueidentifier NOT NULL,
        [CreatedBy] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetime2 NULL,
        CONSTRAINT [PK_ExamApplication] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ExamApplication_College_CollegeId] FOREIGN KEY ([CollegeId]) REFERENCES [College] ([CollegeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ExamApplication_ExamMaster_TargetExamId] FOREIGN KEY ([TargetExamId]) REFERENCES [ExamMaster] ([ExamId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ExamApplication_StudentMaster_StdMstId] FOREIGN KEY ([StdMstId]) REFERENCES [StudentMaster] ([StdMstId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE TABLE [ExamFeeSetup] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [ExamId] uniqueidentifier NOT NULL,
        [Kind] nvarchar(10) NOT NULL,
        [OpensAt] datetime2 NULL,
        [ClosesAt] datetime2 NOT NULL,
        [PerSubjectFee] decimal(10,2) NOT NULL,
        [MaxSubjectFee] decimal(10,2) NULL,
        [FixedFee] decimal(10,2) NOT NULL,
        [FixedFeeLabel] nvarchar(100) NULL,
        [LateFeeFrom] datetime2 NULL,
        [LateFee] decimal(10,2) NOT NULL,
        [Notes] nvarchar(1000) NULL,
        [CreatedBy] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetime2 NULL,
        CONSTRAINT [PK_ExamFeeSetup] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ExamFeeSetup_College_CollegeId] FOREIGN KEY ([CollegeId]) REFERENCES [College] ([CollegeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ExamFeeSetup_ExamMaster_ExamId] FOREIGN KEY ([ExamId]) REFERENCES [ExamMaster] ([ExamId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE TABLE [PaymentAccount] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [Provider] nvarchar(20) NOT NULL,
        [MerchantId] nvarchar(100) NULL,
        [SecretsProtected] nvarchar(4000) NULL,
        [IsTestMode] bit NOT NULL,
        [IsEnabled] bit NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [UpdatedBy] uniqueidentifier NULL,
        CONSTRAINT [PK_PaymentAccount] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PaymentAccount_College_CollegeId] FOREIGN KEY ([CollegeId]) REFERENCES [College] ([CollegeId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE TABLE [ReceiptCounter] (
        [CollegeId] uniqueidentifier NOT NULL,
        [Series] nvarchar(40) NOT NULL,
        [LastNo] int NOT NULL,
        CONSTRAINT [PK_ReceiptCounter] PRIMARY KEY ([CollegeId], [Series]),
        CONSTRAINT [FK_ReceiptCounter_College_CollegeId] FOREIGN KEY ([CollegeId]) REFERENCES [College] ([CollegeId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE TABLE [ExamApplicationSubject] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [ApplicationId] uniqueidentifier NOT NULL,
        [SubjectId] uniqueidentifier NOT NULL,
        [Heads] nvarchar(200) NULL,
        CONSTRAINT [PK_ExamApplicationSubject] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ExamApplicationSubject_College_CollegeId] FOREIGN KEY ([CollegeId]) REFERENCES [College] ([CollegeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ExamApplicationSubject_ExamApplication_ApplicationId] FOREIGN KEY ([ApplicationId]) REFERENCES [ExamApplication] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE TABLE [ExamFeeCategoryRate] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [FeeSetupId] uniqueidentifier NOT NULL,
        [Category] nvarchar(50) NOT NULL,
        [IsExempt] bit NOT NULL,
        [PerSubjectFee] decimal(10,2) NULL,
        [FixedFee] decimal(10,2) NULL,
        CONSTRAINT [PK_ExamFeeCategoryRate] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ExamFeeCategoryRate_College_CollegeId] FOREIGN KEY ([CollegeId]) REFERENCES [College] ([CollegeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ExamFeeCategoryRate_ExamFeeSetup_FeeSetupId] FOREIGN KEY ([FeeSetupId]) REFERENCES [ExamFeeSetup] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE TABLE [PaymentOrder] (
        [Id] uniqueidentifier NOT NULL,
        [CollegeId] uniqueidentifier NULL,
        [ApplicationId] uniqueidentifier NOT NULL,
        [OrderNo] nvarchar(40) NOT NULL,
        [Amount] decimal(10,2) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [PaymentAccountId] uniqueidentifier NULL,
        [Provider] nvarchar(20) NOT NULL,
        [IsTestMode] bit NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [GatewayTxnId] nvarchar(100) NULL,
        [Mode] nvarchar(50) NULL,
        [Bank] nvarchar(100) NULL,
        [GatewayStatus] nvarchar(100) NULL,
        [Message] nvarchar(500) NULL,
        [ReturnBaseUrl] nvarchar(300) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ConfirmedAt] datetime2 NULL,
        [LastCheckedAt] datetime2 NULL,
        [NextCheckAt] datetime2 NULL,
        [CheckCount] int NOT NULL,
        [ConcurrencyStamp] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_PaymentOrder] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PaymentOrder_College_CollegeId] FOREIGN KEY ([CollegeId]) REFERENCES [College] ([CollegeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PaymentOrder_ExamApplication_ApplicationId] FOREIGN KEY ([ApplicationId]) REFERENCES [ExamApplication] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PaymentOrder_PaymentAccount_PaymentAccountId] FOREIGN KEY ([PaymentAccountId]) REFERENCES [PaymentAccount] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    EXEC(N'UPDATE [TaskType] SET [ExpiryRule] = N''DIE_ON_DEADLINE'', [Name] = N''Apply for exam''
    WHERE [Code] = N''ATKT_PAYMENT'';
    SELECT @@ROWCOUNT');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_ExamApplication_CollegeId_TargetExamId_Status] ON [ExamApplication] ([CollegeId], [TargetExamId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ExamApplication_StdMstId_TargetExamId] ON [ExamApplication] ([StdMstId], [TargetExamId]) WHERE [IsDeleted] = 0 AND [Status] <> ''Cancelled'' AND [Status] <> ''Refunded''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_ExamApplication_TargetExamId] ON [ExamApplication] ([TargetExamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ExamApplicationSubject_ApplicationId_SubjectId] ON [ExamApplicationSubject] ([ApplicationId], [SubjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_ExamApplicationSubject_CollegeId] ON [ExamApplicationSubject] ([CollegeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_ExamFeeCategoryRate_CollegeId] ON [ExamFeeCategoryRate] ([CollegeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ExamFeeCategoryRate_FeeSetupId_Category] ON [ExamFeeCategoryRate] ([FeeSetupId], [Category]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ExamFeeSetup_CollegeId_ExamId] ON [ExamFeeSetup] ([CollegeId], [ExamId]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_ExamFeeSetup_ExamId] ON [ExamFeeSetup] ([ExamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PaymentAccount_CollegeId] ON [PaymentAccount] ([CollegeId]) WHERE [CollegeId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_PaymentOrder_ApplicationId] ON [PaymentOrder] ([ApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_PaymentOrder_CollegeId] ON [PaymentOrder] ([CollegeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PaymentOrder_OrderNo] ON [PaymentOrder] ([OrderNo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_PaymentOrder_PaymentAccountId] ON [PaymentOrder] ([PaymentAccountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    CREATE INDEX [IX_PaymentOrder_Status_NextCheckAt] ON [PaymentOrder] ([Status], [NextCheckAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127085711_AddExamApplicationsAndPayments'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127085711_AddExamApplicationsAndPayments', N'9.0.2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    ALTER TABLE [ExamApplication] ADD [DeclaredAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    ALTER TABLE [CollegeSettings] ADD [ExamFormDeclaration] nvarchar(2000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    ALTER TABLE [CollegeSettings] ADD [ExamFormNote] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127110620_AddExamFormWording', N'9.0.2');
END;

COMMIT;
GO


GO
-- The two new screens in the permission catalog (so college admins can tick them for staff roles on Role Master).
SET QUOTED_IDENTIFIER ON;
INSERT Permission (PermissionId, PermissionFormName, PermissionModuleName, CreatedAt, IsDeleted)
SELECT NEWID(), N'Exam Fees', N'Conduct Exam', SYSUTCDATETIME(), 0
WHERE NOT EXISTS (SELECT 1 FROM Permission p WHERE p.IsDeleted = 0 AND p.PermissionFormName IN (N'Exam Fees', N'Exam Fee', N'ATKT Fees', N'Revaluation Fees'));
INSERT Permission (PermissionId, PermissionFormName, PermissionModuleName, CreatedAt, IsDeleted)
SELECT NEWID(), N'Exam Applications', N'Conduct Exam', SYSUTCDATETIME(), 0
WHERE NOT EXISTS (SELECT 1 FROM Permission p WHERE p.IsDeleted = 0 AND p.PermissionFormName IN (N'Exam Applications', N'ATKT Applications', N'Exam Fee Report', N'Fee Report'));
SELECT PermissionModuleName, PermissionFormName FROM Permission WHERE IsDeleted = 0 AND PermissionModuleName = N'Conduct Exam' ORDER BY PermissionFormName;
SELECT MigrationId FROM __EFMigrationsHistory WHERE MigrationId >= N'20261126' ORDER BY MigrationId;
GO
SET NOEXEC OFF;
GO

GO
/* ======================================== PART 3: PRICE-SET RULES + GRACE FIELDS ======================================== */
/*
  GradeSphere LIVE update 2026-12-01: billing price-set rules (Nitesh) + ordinance engine (grace "all or nothing",
  grace marks chart). Run ONCE in SSMS on the database GradeSphereApp, AFTER LiveUpdate-Billing.sql and
  LiveUpdate-ExamApplications.sql, after stopping the API app pool and before copying the new API files.
  Safe to run again: each migration checks __EFMigrationsHistory and is skipped when already done.
  Adds 2 migrations, columns only, nothing removed:
    - AddPdfPriceSetRulesAndClaimRoles: BillingPriceSet.RulesJson; StaffBillingClaim.AdditionalDutiesJson,
      AssignedRolesJson, CreditTier, CurriculumType, ExamHours, ProgramLevel; StaffBillItem.CreditTier, ExamHours, MarksTier.
    - AddGraceAllOrNothingAndChart: RuleAction.AllOrNothing (default 0) and RuleAction.GraceChart (NULL). Existing rules
      keep working exactly as before. No rule is changed: set up the new @ tiers on the Ordinances page afterwards.
  (AddExamFormWording is listed below too; it is already applied by LiveUpdate-ExamApplications.sql and is skipped.)
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
IF DB_NAME() <> N'GradeSphereApp'
BEGIN
    RAISERROR(N'Wrong database: select GradeSphereApp and run again. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO
IF NOT EXISTS (SELECT 1 FROM __EFMigrationsHistory WHERE MigrationId = N'20261127110620_AddExamFormWording')
BEGIN
    RAISERROR(N'Run LiveUpdate-Billing.sql and LiveUpdate-ExamApplications.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [BillingPriceSet] ADD [RulesJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [AdditionalDutiesJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [AssignedRolesJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [CreditTier] nvarchar(20) NOT NULL DEFAULT N'over2';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [CurriculumType] nvarchar(20) NOT NULL DEFAULT N'Non-NEP';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [ExamHours] nvarchar(10) NOT NULL DEFAULT N'3h';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillingClaim] ADD [ProgramLevel] nvarchar(20) NOT NULL DEFAULT N'UG';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillItem] ADD [CreditTier] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillItem] ADD [ExamHours] nvarchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    ALTER TABLE [StaffBillItem] ADD [MarksTier] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127090000_AddPdfPriceSetRulesAndClaimRoles'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127090000_AddPdfPriceSetRulesAndClaimRoles', N'9.0.2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    ALTER TABLE [ExamApplication] ADD [DeclaredAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    ALTER TABLE [CollegeSettings] ADD [ExamFormDeclaration] nvarchar(2000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    ALTER TABLE [CollegeSettings] ADD [ExamFormNote] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127110620_AddExamFormWording'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127110620_AddExamFormWording', N'9.0.2');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201114934_AddGraceAllOrNothingAndChart'
)
BEGIN
    ALTER TABLE [RuleAction] ADD [AllOrNothing] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201114934_AddGraceAllOrNothingAndChart'
)
BEGIN
    ALTER TABLE [RuleAction] ADD [GraceChart] nvarchar(1000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201114934_AddGraceAllOrNothingAndChart'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261201114934_AddGraceAllOrNothingAndChart', N'9.0.2');
END;

COMMIT;
GO


SET NOEXEC OFF;
GO

GO
/* ======================================== PART 4: ORDINANCE RULES ======================================== */
/*
  GradeSphere LIVE update 2026-12-02: ordinance RULES for every pattern (VIVA). Run in SSMS on GradeSphereApp AFTER
  LiveUpdate-20261201.sql (it adds the AllOrNothing column) and after the 1805 API zip is in place.
  Safe to run again: nothing is added twice (rules by name, rule sets by pattern + exam type).

  Part A, pattern "NEP - R-24" (owner decisions 2026-12-01):
    - switches OFF "O.5042-A Grace for Head Passing" (@): it graced some failing heads and left others failing;
    - adds the approved autonomous @ grace in tiers, each "all or nothing" (only if every failing head/subject then
      passes; none if a head is absent), symbol @, run right after * (O.5045-A):
        @ Grace: 3 failing heads/subjects -> up to 2 marks each, 6 in total, at most 3
        @ Grace: 2 failing heads/subjects -> up to 3 marks each, 6 in total, at most 2
        @ Grace: 1 failing head/subject   -> up to 3 marks,      3 in total, at most 1
    - O.5044-A Distinction Grace and O.5043-A Higher Grade stay OFF (the old system never applied them).
  Part B, every other pattern of the same college (today: NEP R-26, R-26, Rev - 22) and NEP - R-24 itself:
    - creates the missing rule sets "Regular Exam" (Regular), "KT / ATKT Exam" (KT) and "Re-Exam" (Re-Exam) as copies of
      NEP - R-24's Regular / KT sets after Part A (same rules, same on/off, same 10-Point grade scale). Rule sets that
      already exist are left alone. Without a rule set a pattern's results cannot be processed.
  Change the grade scale or a rule per pattern later on the Ordinances page. Results change only when reprocessed.
*/
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
IF DB_NAME() <> N'GradeSphereApp'
BEGIN
    RAISERROR(N'Wrong database: select GradeSphereApp and run again. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO
IF COL_LENGTH(N'dbo.RuleAction', N'AllOrNothing') IS NULL
BEGIN
    RAISERROR(N'Run LiveUpdate-20261201.sql first (the AllOrNothing column is missing). Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

DECLARE @SrcPattern uniqueidentifier = 'D5A0547D-492A-415A-AF8E-FAC1D3BB93C9';   -- NEP - R-24
DECLARE @SrcRegular uniqueidentifier = 'BB4ED489-9B19-4CE4-9277-B3E53D89B3BA';   -- NEP - R-24 / Regular Exam
DECLARE @SrcKT      uniqueidentifier = 'A3AB0EF7-7552-4676-8EFB-D0D55277FB9B';   -- NEP - R-24 / KT / ATKT Exam
DECLARE @Now datetime2 = SYSUTCDATETIME();

IF NOT EXISTS (SELECT 1 FROM RuleSet WHERE RuleSetId = @SrcRegular AND IsDeleted = 0)
   OR NOT EXISTS (SELECT 1 FROM RuleSet WHERE RuleSetId = @SrcKT AND IsDeleted = 0)
BEGIN
    RAISERROR(N'The NEP - R-24 rule sets were not found on this database. Nothing was changed.', 16, 1);
    RETURN;
END
DECLARE @College uniqueidentifier = (SELECT CollegeId FROM PatternMaster WHERE PatternId = @SrcPattern);

BEGIN TRANSACTION;

/* ---------- Part A: NEP - R-24 ---------- */
UPDATE [Rule] SET IsEnabled = 0, UpdatedAt = @Now
WHERE RuleSetId IN (@SrcRegular, @SrcKT) AND IsDeleted = 0 AND Name = N'O.5042-A Grace for Head Passing' AND IsEnabled = 1;
DECLARE @Off int = @@ROWCOUNT;

DECLARE @Tiers TABLE (Failing int, PerUnit decimal(18,2), Pool decimal(18,2), Name nvarchar(100));
INSERT @Tiers VALUES (3, 2, 6, N'@ Grace: 3 failing heads/subjects'),
                     (2, 3, 6, N'@ Grace: 2 failing heads/subjects'),
                     (1, 3, 3, N'@ Grace: 1 failing head/subject');
DECLARE @New TABLE (RuleId uniqueidentifier, Name nvarchar(100));
INSERT [Rule] (RuleId, Name, Priority, IsEnabled, RuleSetId, CreatedAt, IsDeleted, OrdinanceSymbol, StopOnSuccess)
OUTPUT inserted.RuleId, inserted.Name INTO @New
SELECT NEWID(), t.Name, 2, 1, s.Id, @Now, 0, N'@', 0
FROM (VALUES (@SrcRegular), (@SrcKT)) s(Id) CROSS JOIN @Tiers t
WHERE NOT EXISTS (SELECT 1 FROM [Rule] r WHERE r.RuleSetId = s.Id AND r.Name = t.Name AND r.IsDeleted = 0);
INSERT RuleCondition (ConditionId, FactName, Operator, Value, RuleId, CreatedAt, IsDeleted)
SELECT NEWID(), N'FailedHeadCount', N'==', CAST(t.Failing AS nvarchar(10)), n.RuleId, @Now, 0
FROM @New n JOIN @Tiers t ON t.Name = n.Name;
INSERT RuleAction (ActionId, ActionType, CalculationMode, Param1Type, Param1Value, Param2Type, Param2Value, MaxLimit,
                   MaxTargetCount, Target, RuleId, CreatedAt, IsDeleted, Expression, AllOrNothing, GraceChart)
SELECT NEWID(), N'AddGrace', N'Fixed', N'Value', t.PerUnit, N'None', NULL, t.Pool,
       t.Failing, N'FailingHeads', n.RuleId, @Now, 0, NULL, 1, NULL
FROM @New n JOIN @Tiers t ON t.Name = n.Name;
DECLARE @Added int = (SELECT COUNT(*) FROM @New);

/* ---------- Part B: copy to every pattern ---------- */
-- Targets: each pattern of the college x each exam type that has no rule set yet.
DECLARE @Targets TABLE (Seq int IDENTITY, PatternId uniqueidentifier, Name nvarchar(100), ExamType nvarchar(50), Key_ nvarchar(20), SourceId uniqueidentifier);
INSERT @Targets (PatternId, Name, ExamType, Key_, SourceId)
SELECT p.PatternId, k.Name, k.ExamType, k.Key_, k.SourceId
FROM PatternMaster p
CROSS JOIN (VALUES (N'Regular Exam',   N'Regular', N'REGULAR', @SrcRegular),
                   (N'KT / ATKT Exam', N'KT',      N'ATKT',    @SrcKT),
                   (N'Re-Exam',        N'Re-Exam', N'REEXAM',  @SrcKT)) k(Name, ExamType, Key_, SourceId)
WHERE p.IsDeleted = 0 AND (p.CollegeId = @College OR (@College IS NULL AND p.CollegeId IS NULL))
  AND NOT EXISTS (
      SELECT 1 FROM RuleSet rs
      WHERE rs.PatternId = p.PatternId AND rs.IsDeleted = 0
        AND CASE WHEN UPPER(REPLACE(REPLACE(REPLACE(ISNULL(rs.ExamType, rs.Name), '.', ''), '-', ''), ' ', '')) IN (N'KT', N'ATKT', N'KTATKTEXAM')
                 THEN N'ATKT'
                 ELSE UPPER(REPLACE(REPLACE(REPLACE(ISNULL(rs.ExamType, rs.Name), '.', ''), '-', ''), ' ', '')) END = k.Key_);

DECLARE @i int = 1, @n int = (SELECT COUNT(*) FROM @Targets), @SetsMade int = 0;
DECLARE @RuleMap TABLE (OldId uniqueidentifier, NewId uniqueidentifier);
WHILE @i <= @n
BEGIN
    DECLARE @Pat uniqueidentifier, @Name nvarchar(100), @Type nvarchar(50), @Src uniqueidentifier, @NewSet uniqueidentifier;
    SET @NewSet = NEWID();
    SELECT @Pat = PatternId, @Name = Name, @Type = ExamType, @Src = SourceId FROM @Targets WHERE Seq = @i;

    INSERT RuleSet (RuleSetId, CollegeId, Name, ExamType, IsActive, CreatedAt, PatternId, GradeMasterId, IsDeleted)
    SELECT @NewSet, CollegeId, @Name, @Type, 1, @Now, @Pat, GradeMasterId, 0 FROM RuleSet WHERE RuleSetId = @Src;

    DELETE @RuleMap;
    INSERT @RuleMap (OldId, NewId) SELECT RuleId, NEWID() FROM [Rule] WHERE RuleSetId = @Src AND IsDeleted = 0;
    INSERT [Rule] (RuleId, Name, Priority, IsEnabled, RuleSetId, CreatedAt, IsDeleted, OrdinanceSymbol, StopOnSuccess)
    SELECT m.NewId, r.Name, r.Priority, r.IsEnabled, @NewSet, @Now, 0, r.OrdinanceSymbol, r.StopOnSuccess
    FROM [Rule] r JOIN @RuleMap m ON m.OldId = r.RuleId;
    INSERT RuleCondition (ConditionId, FactName, Operator, Value, RuleId, CreatedAt, IsDeleted)
    SELECT NEWID(), c.FactName, c.Operator, c.Value, m.NewId, @Now, 0
    FROM RuleCondition c JOIN @RuleMap m ON m.OldId = c.RuleId WHERE c.IsDeleted = 0;
    INSERT RuleAction (ActionId, ActionType, CalculationMode, Param1Type, Param1Value, Param2Type, Param2Value, MaxLimit,
                       MaxTargetCount, Target, RuleId, CreatedAt, IsDeleted, Expression, AllOrNothing, GraceChart)
    SELECT NEWID(), a.ActionType, a.CalculationMode, a.Param1Type, a.Param1Value, a.Param2Type, a.Param2Value, a.MaxLimit,
           a.MaxTargetCount, a.Target, m.NewId, @Now, 0, a.Expression, a.AllOrNothing, a.GraceChart
    FROM RuleAction a JOIN @RuleMap m ON m.OldId = a.RuleId WHERE a.IsDeleted = 0;

    SET @SetsMade += 1;
    SET @i += 1;
END

COMMIT;

PRINT CONCAT(N'NEP - R-24: O.5042-A switched off in ', @Off, N' rule set(s); @ tier rules added: ', @Added, N' (0 = already there).');
PRINT CONCAT(N'Rule sets created: ', @SetsMade, N' (0 = every pattern already has Regular, KT and Re-Exam).');

-- Result: every pattern, its rule sets and rules (run order).
SELECT p.PatternName AS Pattern, rs.Name AS RuleSet, rs.ExamType, g.Name AS GradeScale, r.Priority,
       CASE r.IsEnabled WHEN 1 THEN N'ON' ELSE N'off' END AS State, r.OrdinanceSymbol AS Symbol, r.Name AS RuleName
FROM PatternMaster p
JOIN RuleSet rs ON rs.PatternId = p.PatternId AND rs.IsDeleted = 0
LEFT JOIN GradeMaster g ON g.GradeMasterId = rs.GradeMasterId
LEFT JOIN [Rule] r ON r.RuleSetId = rs.RuleSetId AND r.IsDeleted = 0
WHERE p.IsDeleted = 0 AND (p.CollegeId = @College OR (@College IS NULL AND p.CollegeId IS NULL))
ORDER BY p.PatternName, rs.Name, r.Priority, r.Name;
GO
SET NOEXEC OFF;
GO

GO
SET NOEXEC OFF;
GO
