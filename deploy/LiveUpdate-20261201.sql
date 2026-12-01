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
