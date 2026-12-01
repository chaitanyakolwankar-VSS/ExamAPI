/*
  GradeSphere LIVE update: ordinance engine Phase 1 (grace "all or nothing" and the grace marks chart).
  Run ONCE in SSMS on the database GradeSphereApp, AFTER LiveUpdate-Billing.sql and LiveUpdate-ExamApplications.sql,
  after stopping the API app pool and before copying the new API files. Safe to run again: the migration checks
  __EFMigrationsHistory and is skipped when already done.
  Adds 1 migration (AddGraceAllOrNothingAndChart): two columns on RuleAction, AllOrNothing (bit, default 0) and
  GraceChart (nvarchar(1000), NULL). Existing rules keep working exactly as before (AllOrNothing = 0, no chart).
  No rule is changed by this script: the new @ tiers are set up by staff on the Ordinances page afterwards
  ("Add from a template" -> "Autonomous - @ grace in tiers"), then tested with "Test on a student" before switching on.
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
    RAISERROR(N'Run LiveUpdate-ExamApplications.sql first. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

BEGIN TRANSACTION;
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
