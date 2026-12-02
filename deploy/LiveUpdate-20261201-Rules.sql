/*
  GradeSphere LIVE update 2026-12-01 (part 2 of 2): ordinance RULES for VIVA, pattern "NEP - R-24".
  Run in SSMS on GradeSphereApp AFTER LiveUpdate-20261201.sql (needs the new AllOrNothing column) and after the
  1805 API zip is in place. Safe to run again: rules are only added when a rule with the same name is not there.

  What it does (owner decisions 2026-12-01):
    1. Switches OFF "O.5042-A Grace for Head Passing" (@): it gave grace to some failing heads and left others failing.
    2. Adds the approved autonomous @ grace in tiers, each "all or nothing" (given only if every failing
       head/subject then passes; none if a head is absent), symbol @, run right after * (O.5045-A, priority 1):
         @ Grace: 3 failing heads/subjects  -> up to 2 marks each, 6 in total, at most 3
         @ Grace: 2 failing heads/subjects  -> up to 3 marks each, 6 in total, at most 2
         @ Grace: 1 failing head/subject    -> up to 3 marks,      3 in total, at most 1
    3. Leaves O.5044-A Distinction Grace and O.5043-A Higher Grade OFF (the old system never applied them either).
  Choose the rule sets with the two switches below (1 = change it, 0 = leave it as it is).
  Results change only when the result is processed again (Generate Result / reprocess).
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

DECLARE @ApplyRegular bit = 1;   -- NEP - R-24 / Regular Exam
DECLARE @ApplyKT      bit = 1;   -- NEP - R-24 / KT / ATKT Exam

DECLARE @Sets TABLE (RuleSetId uniqueidentifier PRIMARY KEY, Label nvarchar(50));
IF @ApplyRegular = 1 INSERT @Sets VALUES ('BB4ED489-9B19-4CE4-9277-B3E53D89B3BA', N'Regular Exam');
IF @ApplyKT = 1      INSERT @Sets VALUES ('A3AB0EF7-7552-4676-8EFB-D0D55277FB9B', N'KT / ATKT Exam');

IF EXISTS (SELECT 1 FROM @Sets s WHERE NOT EXISTS (SELECT 1 FROM RuleSet r WHERE r.RuleSetId = s.RuleSetId AND r.IsDeleted = 0))
BEGIN
    RAISERROR(N'A NEP - R-24 rule set was not found on this database. Nothing was changed.', 16, 1);
    RETURN;
END

DECLARE @Tiers TABLE (Failing int, PerUnit decimal(18,2), Pool decimal(18,2), Name nvarchar(100));
INSERT @Tiers VALUES
    (3, 2, 6, N'@ Grace: 3 failing heads/subjects'),
    (2, 3, 6, N'@ Grace: 2 failing heads/subjects'),
    (1, 3, 3, N'@ Grace: 1 failing head/subject');

DECLARE @Now datetime2 = SYSUTCDATETIME();

BEGIN TRANSACTION;

-- 1. O.5042-A off in the chosen rule sets.
UPDATE r SET r.IsEnabled = 0, r.UpdatedAt = @Now
FROM [Rule] r JOIN @Sets s ON s.RuleSetId = r.RuleSetId
WHERE r.IsDeleted = 0 AND r.Name = N'O.5042-A Grace for Head Passing' AND r.IsEnabled = 1;
PRINT CONCAT(N'O.5042-A switched off in ', @@ROWCOUNT, N' rule set(s).');

-- 2. The three @ tiers, once per rule set.
DECLARE @New TABLE (RuleId uniqueidentifier, RuleSetId uniqueidentifier, Failing int);
INSERT [Rule] (RuleId, Name, Priority, IsEnabled, RuleSetId, CreatedAt, IsDeleted, OrdinanceSymbol, StopOnSuccess)
OUTPUT inserted.RuleId, inserted.RuleSetId, NULL INTO @New (RuleId, RuleSetId, Failing)
SELECT NEWID(), t.Name, 2, 1, s.RuleSetId, @Now, 0, N'@', 0
FROM @Sets s CROSS JOIN @Tiers t
WHERE NOT EXISTS (SELECT 1 FROM [Rule] r WHERE r.RuleSetId = s.RuleSetId AND r.Name = t.Name AND r.IsDeleted = 0);

UPDATE n SET n.Failing = t.Failing
FROM @New n JOIN [Rule] r ON r.RuleId = n.RuleId JOIN @Tiers t ON t.Name = r.Name;

INSERT RuleCondition (ConditionId, FactName, Operator, Value, RuleId, CreatedAt, IsDeleted)
SELECT NEWID(), N'FailedHeadCount', N'==', CAST(n.Failing AS nvarchar(10)), n.RuleId, @Now, 0
FROM @New n;

INSERT RuleAction (ActionId, ActionType, CalculationMode, Param1Type, Param1Value, Param2Type, Param2Value, MaxLimit,
                   MaxTargetCount, Target, RuleId, CreatedAt, IsDeleted, Expression, AllOrNothing, GraceChart)
SELECT NEWID(), N'AddGrace', N'Fixed', N'Value', t.PerUnit, N'None', NULL, t.Pool,
       t.Failing, N'FailingHeads', n.RuleId, @Now, 0, NULL, 1, NULL
FROM @New n JOIN @Tiers t ON t.Failing = n.Failing;
DECLARE @Added int = (SELECT COUNT(*) FROM @New);
PRINT CONCAT(N'@ tier rules added: ', @Added, N' (0 = already there).');

COMMIT;

-- What the rule sets look like now (run order).
SELECT s.Label AS RuleSet, r.Priority, CASE r.IsEnabled WHEN 1 THEN N'ON' ELSE N'off' END AS State,
       r.OrdinanceSymbol AS Symbol, r.Name
FROM [Rule] r JOIN @Sets s ON s.RuleSetId = r.RuleSetId
WHERE r.IsDeleted = 0
ORDER BY s.Label, r.Priority, r.Name;
GO
SET NOEXEC OFF;
GO
