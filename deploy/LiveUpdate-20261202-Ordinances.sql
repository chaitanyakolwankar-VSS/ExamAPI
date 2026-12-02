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
