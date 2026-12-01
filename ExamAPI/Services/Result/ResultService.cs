using ExamAPI.Data;
using ExamAPI.DTOs;
using ExamAPI.Models;
using ExamAPI.Services.Common;
using ExamAPI.Services.Lookup;
using ExamAPI.Services.Result.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;

namespace ExamAPI.Services.Result
{
    public class ResultService : IResultService
    {
        private readonly ApplicationDbContext _context;
        private readonly EngineRegistry _registry;
        private readonly ILogger<ResultService>? _logger;
        private const string FAIL_GRADE = "F";

        public ResultService(ApplicationDbContext context, EngineRegistry registry, ILogger<ResultService>? logger = null)
        {
            _context = context;
            _registry = registry;
            _logger = logger;
        }

        public async Task<ApiResponseDto<object>> ProcessResultsAsync(ProcessResultRequest request, Guid collegeId)
        {
            try
            {
                // 1. Fetch Students who have marks entry for this exam and match the requested branch
                var marksQuery = _context.MarksMasters
                    .Include(mm => mm.Student)
                    .Include(mm => mm.StudentMarks)
                    .Include(mm => mm.Exam)
                    .Where(mm => mm.Student != null
                        && mm.Student.CollegeId == collegeId
                        && mm.ExamId == request.ExamId
                        && mm.SemesterId == request.SemId
                        && mm.Pattern == request.Pattern
                        && mm.Exam != null
                        && mm.Exam.CourseId == request.BranchId
                        && !mm.IsDeleted);

                if (request.IsSingleStudent && !string.IsNullOrEmpty(request.StudentId))
                {
                    marksQuery = marksQuery.Where(mm => mm.StudentID == request.StudentId);
                }

                var marksRecords = await marksQuery.ToListAsync();

                if (!marksRecords.Any())
                {
                    return new ApiResponseDto<object> { Success = false, Message = "No marks records found for the selected criteria." };
                }

                var exam = await _context.Exams
                    .FirstOrDefaultAsync(e => e.ExamId == request.ExamId && !e.IsDeleted);

                if (exam == null)
                {
                    return new ApiResponseDto<object> { Success = false, Message = "Selected exam was not found." };
                }

                if (exam.CourseId != request.BranchId)
                {
                    return new ApiResponseDto<object> { Success = false, Message = "Selected exam does not belong to the requested branch." };
                }

                if (exam.IsLocked)
                {
                    return new ApiResponseDto<object> { Success = false, Message = "This exam is locked. Result processing is not allowed." };
                }

                // 2. Validation: Check if all marks are entered. Absent marks are complete entries and remain failures.
                var incompleteRecords = marksRecords
                    .Where(mm => mm.StudentMarks == null || mm.StudentMarks.Any(sm => sm.Marks == null && !sm.IsAbsent))
                    .ToList();
                if (incompleteRecords.Any())
                {
                    var studentIds = string.Join(", ", incompleteRecords.Take(5).Select(mm => mm.StudentID));
                    return new ApiResponseDto<object>
                    {
                        Success = false,
                        Message = $"Marks entry incomplete for some students (e.g., {studentIds}). Kindly complete marks entry first."
                    };
                }

                // 4. Fetch RuleSet. Link via ExamType field, falling back to name matching for backward compatibility.
                var ruleSet = await FindRuleSetAsync(request.Pattern, exam, includeDisabledRules: false);

                if (ruleSet == null)
                {
                    return new ApiResponseDto<object>
                    {
                        Success = false,
                        Message = $"No active rule set found for pattern '{request.Pattern}' and exam type '{exam.ExamType}'. Ensure a RuleSet is configured for this Exam Type."
                    };
                }

                // Resolution limits are loaded ONCE per exam. ResolutionMaster is the only source of
                // truth for '^': every run re-derives it from these, so a lowered limit revokes on
                // the next run and a first-time limit applies on the first.
                var resolutionRows = await _context.Resolution
                    .Where(r => r.ExamID == request.ExamId && !r.IsDeleted)
                    .ToListAsync();
                var resolutionLimits = ResolutionDerivation.ParseLimits(resolutionRows);

                // 5. Process each student. Everything a student's result needs is loaded for the whole class in
                // one batch (one split query per related table), not one round of queries per student.
                var marksIds = marksRecords.Select(mm => mm.MarksId).ToList();
                var fullRecords = await _context.MarksMasters
                    .Include(m => m.Student)
                    .Include(m => m.StudentMarks)
                        .ThenInclude(sm => sm.Subject)
                    .Include(m => m.StudentMarks)
                        .ThenInclude(sm => sm.CreditMaster)
                            .ThenInclude(cm => cm.Credits)
                    .Include(m => m.SubjectResults)
                    .AsSplitQuery()
                    .Where(m => marksIds.Contains(m.MarksId))
                    .ToDictionaryAsync(m => m.MarksId);

                foreach (var mm in marksRecords)
                {
                    if (fullRecords.TryGetValue(mm.MarksId, out var fullMm))
                    {
                        await ProcessStudentResult(fullMm, request, ruleSet, resolutionLimits);
                    }
                }

                await _context.SaveChangesAsync();

                return new ApiResponseDto<object> { Success = true, Message = "Results processed successfully." };
            }
            catch (Exception ex)
            {
                return new ApiResponseDto<object> { Success = false, Message = $"Error processing results: {ExamAPI.Services.Common.SafeError.Message(ex)}" };
            }
        }

        private async Task ProcessStudentResult(MarksMaster marksMaster, ProcessResultRequest request, RuleSet ruleSet,
            IReadOnlyDictionary<Guid, int> resolutionLimits)
        {
            if (marksMaster.StudentMarks == null) return;

            await RunPipelineAsync(marksMaster, ruleSet.Rules, ruleSet.GradeMaster, resolutionLimits, trace: null, dryRun: false);
            await UpdateAcademicRecord(marksMaster);
        }

        /// <summary>
        /// "Test on a student": runs the very same pipeline as result processing on a student's detached
        /// (AsNoTracking) marks and never touches the database. <paramref name="rules"/> may be empty to get the
        /// "before the ordinance" verdict. Records into <paramref name="trace"/> when it is given.
        /// </summary>
        internal Task DryRunAsync(MarksMaster marksMaster, IEnumerable<Rule> rules, GradeMaster? gradeMaster,
            IReadOnlyDictionary<Guid, int> resolutionLimits, RuleTrace? trace)
            => RunPipelineAsync(marksMaster, rules, gradeMaster, resolutionLimits, trace, dryRun: true);

        /// <summary>
        /// Loads the rule set for a pattern + exam type. Result processing wants enabled rules only; the preview
        /// also wants the disabled ones so it can list them.
        /// </summary>
        internal async Task<RuleSet?> FindRuleSetAsync(string? pattern, ExamMaster exam, bool includeDisabledRules)
        {
            var ruleSets = await _context.RuleSets
                .Include(rs => rs.Rules!.Where(r => includeDisabledRules || r.IsEnabled).OrderBy(r => r.Priority))
                    .ThenInclude(r => r.Conditions)
                .Include(rs => rs.Rules!.Where(r => includeDisabledRules || r.IsEnabled).OrderBy(r => r.Priority))
                    .ThenInclude(r => r.Actions)
                .Include(rs => rs.Pattern)
                .Include(rs => rs.GradeMaster)
                    .ThenInclude(gm => gm!.Thresholds)
                .Where(rs => rs.Pattern!.PatternName == pattern && rs.IsActive && !rs.IsDeleted)
                .ToListAsync();

            return ruleSets.FirstOrDefault(rs =>
                (rs.ExamType != null && ExamTypeKeys.Canonical(rs.ExamType) == ExamTypeKeys.Canonical(exam.ExamType)) ||
                (rs.ExamType == null && IsRuleSetForExamType(rs.Name, exam.ExamType)));
        }

        private async Task RunPipelineAsync(MarksMaster marksMaster, IEnumerable<Rule>? rules, GradeMaster? gradeMaster,
            IReadOnlyDictionary<Guid, int> resolutionLimits, RuleTrace? trace, bool dryRun)
        {
            if (marksMaster.StudentMarks == null) return;

            // Back to what staff typed: marks = raw, no resolution, no grace symbol.
            foreach (var sm in marksMaster.StudentMarks)
            {
                ResetAppliedGrace(sm);
            }

            // Resolution ('^') is derived from ResolutionMaster BEFORE the rule phases, so ordinance
            // grace is computed from the post-resolution deficit and skips resolved heads/subjects.
            foreach (var subjectHeads in marksMaster.StudentMarks.GroupBy(sm => sm.SubjectId))
            {
                ResolutionDerivation.Apply(subjectHeads, resolutionLimits);
            }

            // Ordinance symbols are re-derived from the rules on every run, so clear the
            // previous verdict first. AddBonusSGPIHandler/SetResultRemarkHandler APPEND to
            // ResultRemark, so without this a reprocess accumulates ("#" -> "# #" -> "# # #").
            marksMaster.ResultRemark = null;

            // The subject rows must exist before Phase 1b so a combined-subject grace award has
            // somewhere to land; Phase 2 then fills in the totals and the verdict.
            EnsureSubjectResults(marksMaster, dryRun);

            // Phase 1: Rule Evaluation & Sorting Actions
            var pendingActions = new List<(Rule Rule, RuleAction Action)>();
            Rule? stoppedBy = null;
            foreach (var rule in rules ?? Enumerable.Empty<Rule>())
            {
                if (stoppedBy != null)
                {
                    // Only reached with a trace: show the rest as "not checked" instead of dropping them.
                    if (trace == null) break;
                    var skipped = trace.For(rule);
                    skipped.SkippedByStop = true;
                    skipped.StoppedBy = stoppedBy.Name;
                    continue;
                }

                var met = trace == null
                    ? await EvaluateRule(marksMaster.Student, marksMaster, rule)
                    : await EvaluateRuleTraced(marksMaster.Student, marksMaster, rule, trace.For(rule));
                if (met)
                {
                    foreach (var action in rule.Actions)
                    {
                        pendingActions.Add((rule, action));
                    }
                    if (rule.StopOnSuccess)
                    {
                        if (trace == null) break;
                        stoppedBy = rule;
                    }
                }
            }

            // Phase 1b: Pre-calculation Handlers (e.g. AddGrace)
            foreach (var (rule, action) in pendingActions.Where(x => x.Action.ActionType != "DowngradeGP" && x.Action.ActionType != "AddBonusSGPI" && x.Action.ActionType != "SetResult"))
            {
                var handler = _registry.GetActionHandler(action.ActionType);
                if (handler != null)
                {
                    await ExecuteActionAsync(handler, marksMaster, rule, action, trace);
                }
            }

            // Phase 2: Calculate Base GradePoints
            CalculateBaseGradePoints(marksMaster, gradeMaster);

            // Phase 3: Downgrade GP Handlers
            foreach (var (rule, action) in pendingActions.Where(x => x.Action.ActionType == "DowngradeGP"))
            {
                var handler = _registry.GetActionHandler(action.ActionType);
                if (handler != null)
                {
                    await ExecuteActionAsync(handler, marksMaster, rule, action, trace);
                }
            }

            // Phase 4: Calculate Base SGPI
            CalculateBaseSGPI(marksMaster);

            // Phase 5: Bonus SGPI Handlers
            foreach (var (rule, action) in pendingActions.Where(x => x.Action.ActionType == "AddBonusSGPI"))
            {
                var handler = _registry.GetActionHandler(action.ActionType);
                if (handler != null)
                {
                    await ExecuteActionAsync(handler, marksMaster, rule, action, trace);
                }
            }

            // Phase 6: Finalize Results
            foreach (var (rule, action) in pendingActions.Where(x => x.Action.ActionType == "SetResult"))
            {
                var handler = _registry.GetActionHandler(action.ActionType);
                if (handler != null)
                {
                    await ExecuteActionAsync(handler, marksMaster, rule, action, trace);
                }
            }

            marksMaster.SGPI = (decimal)Math.Round((double)(marksMaster.SGPI ?? 0), 2);
        }

        /// <summary>
        /// Creates the missing StudentSubjectResult rows for this student and clears the grace
        /// from the previous run, so the pipeline always has one row per subject to write to.
        /// </summary>
        private void EnsureSubjectResults(MarksMaster marksMaster, bool dryRun = false)
        {
            marksMaster.SubjectResults ??= new List<StudentSubjectResult>();

            // A subject that no longer has any StudentMarks heads (removed from the exam or the
            // assignment) must stop counting toward SGPI, credits and the backlog count.
            var liveSubjectIds = marksMaster.StudentMarks!
                .Where(sm => sm.SubjectId.HasValue)
                .Select(sm => sm.SubjectId!.Value)
                .ToHashSet();
            foreach (var orphan in marksMaster.SubjectResults.Where(r => !liveSubjectIds.Contains(r.SubjectId)).ToList())
            {
                marksMaster.SubjectResults.Remove(orphan);
                if (!dryRun) _context.StudentSubjectResults.Remove(orphan);
            }

            foreach (var group in marksMaster.StudentMarks!.GroupBy(sm => sm.SubjectId))
            {
                if (group.Key is not Guid subjectId) continue;

                var subjectResult = marksMaster.SubjectResults.FirstOrDefault(r => r.SubjectId == subjectId);
                if (subjectResult == null)
                {
                    subjectResult = new StudentSubjectResult
                    {
                        Id = Guid.NewGuid(),
                        MarksId = marksMaster.MarksId,
                        SubjectId = subjectId
                    };
                    marksMaster.SubjectResults.Add(subjectResult);
                    if (!dryRun) _context.StudentSubjectResults.Add(subjectResult);
                }

                // Carry the loaded credit config across so SGPI can read TotalCredits without
                // a second include -- rows reloaded from the DB come back without it.
                var firstHead = group.First();
                subjectResult.CreditsId = firstHead.CreditsId;
                subjectResult.CreditMaster = firstHead.CreditMaster;
                subjectResult.GraceApplied = 0;
                subjectResult.GraceSymbol = null;
            }
        }

        private void CalculateBaseGradePoints(MarksMaster marksMaster, GradeMaster? gradeMaster)
        {
            bool isFail = false;

            foreach (var group in marksMaster.StudentMarks!.GroupBy(sm => sm.SubjectId))
            {
                var subjectResult = marksMaster.SubjectResults!.FirstOrDefault(r => r.SubjectId == group.Key);
                if (subjectResult == null) continue;

                var verdict = SubjectPassEvaluator.Evaluate(group);

                // Head-wise grace is already folded into Marks; combined grace is awarded against
                // the subject total, so it is added here.
                var obtainedTotal = verdict.ObtainedTotal + subjectResult.GraceApplied;
                var subjectPassed = verdict.IsCombined
                    ? obtainedTotal >= verdict.RequiredToPass
                    : verdict.IsPassed;

                double percentage = verdict.OutOfTotal > 0 ? (obtainedTotal * 100.0 / verdict.OutOfTotal) : 0;

                // A failed subject is graded F / 0 without a grade-table lookup, so a hole in the
                // table can never abort the batch on behalf of a subject that needs no grade.
                var (gp, gradeStr) = subjectPassed
                    ? GetGradePointFromPercentage(percentage, gradeMaster)
                    : (0d, FAIL_GRADE);

                subjectResult.ObtainedTotal = obtainedTotal;
                subjectResult.RawObtainedTotal = verdict.RawObtainedTotal;
                subjectResult.OutOfTotal = verdict.OutOfTotal;
                // A failed subject carries the fail grade, not its percentage band -- otherwise the
                // reports that detect failure via Grade == "F" disagree with IsPassed.
                subjectResult.Grade = subjectPassed ? gradeStr : FAIL_GRADE;
                subjectResult.GradePoint = subjectPassed ? (int)gp : 0;
                subjectResult.RawGradePoint = subjectResult.GradePoint;
                subjectResult.IsPassed = subjectPassed;
                subjectResult.SubjectStatus = verdict.IsAllAbsent
                    ? SubjectStatuses.Absent
                    : subjectPassed ? SubjectStatuses.Passed : SubjectStatuses.Failed;

                if (!subjectPassed)
                {
                    isFail = true;
                }
            }

            marksMaster.OverallRemark = isFail ? OverallRemarks.Fail : OverallRemarks.Pass;
        }

        private void CalculateBaseSGPI(MarksMaster marksMaster)
        {
            double totalGradePoints = 0;
            double totalCredits = 0;

            foreach (var subjectResult in marksMaster.SubjectResults!)
            {
                double subjectCredits = double.TryParse(subjectResult.CreditMaster?.TotalCredits, out var c) ? c : 0;

                totalGradePoints += subjectResult.GradePoint * subjectCredits;
                totalCredits += subjectCredits;
            }

            double sgpi = totalCredits > 0 ? totalGradePoints / totalCredits : 0;
            marksMaster.SGPI = (decimal)sgpi;
        }

        private (double GradePoint, string Grade) GetGradePointFromPercentage(double percentage, GradeMaster? gradeMaster)
        {
            if (gradeMaster?.Thresholds != null && gradeMaster.Thresholds.Any())
            {
                var value = (decimal)percentage;
                var ordered = gradeMaster.Thresholds.OrderByDescending(t => t.MinPercentage).ToList();

                var threshold = ordered.FirstOrDefault(t => value >= t.MinPercentage && value <= t.MaxPercentage);
                if (threshold != null) return ((double)threshold.GradePoint, threshold.Grade ?? "P");

                // The percentage fell in a gap between two bands (e.g. 39.995 between 39.99 and 40).
                // That is a grade-table data problem, not a reason to abort every student: use the
                // nearest band below it (or the lowest band when it is under all of them).
                var nearest = ordered.FirstOrDefault(t => value >= t.MinPercentage) ?? ordered.Last();
                _logger?.LogWarning(
                    "Percentage {Percentage} matches no grade threshold in GradeMaster {GradeMasterId}; using the nearest lower band {Grade} ({Min}-{Max}). Check the grade table for gaps.",
                    percentage, gradeMaster.GradeMasterId, nearest.Grade, nearest.MinPercentage, nearest.MaxPercentage);
                return ((double)nearest.GradePoint, nearest.Grade ?? "P");
            }

            throw new InvalidOperationException("GradeMaster is not configured or has no thresholds. Ensure ordinances are correctly set up.");
        }

        private async Task UpdateAcademicRecord(MarksMaster marksMaster)
        {
            var overallResult = await _context.StudentsOverallResults
                .FirstOrDefaultAsync(r => r.StdMstId == marksMaster.StdMstId && r.SemesterId == marksMaster.SemesterId);

            if (overallResult == null)
            {
                overallResult = new StudentsOverallResult
                {
                    Id = Guid.NewGuid(),
                    StdMstId = marksMaster.StdMstId,
                    SemesterId = marksMaster.SemesterId
                };
                _context.StudentsOverallResults.Add(overallResult);
            }

            int failedCount = marksMaster.SubjectResults!.Count(r => !r.IsPassed);
            overallResult.KtTheory = failedCount.ToString();
            overallResult.SGPI = marksMaster.SGPI;
            overallResult.Credits = marksMaster.SubjectResults
                .Sum(r => double.TryParse(r.CreditMaster?.TotalCredits, out var val) ? val : 0)
                .ToString();

            double totalCreditsForSem = double.TryParse(overallResult.Credits, out var semCred) ? semCred : 0;
            overallResult.CreditGradePoint = ((double)(marksMaster.SGPI ?? 0) * totalCreditsForSem).ToString();

            // Compared client-side: SemesterId is a string ("Sem-6"), and a SQL string compare
            // orders "Sem-10" before "Sem-9". A student has only a handful of prior semesters.
            var backlogSemesters = await _context.StudentsOverallResults
                .Where(r => r.StdMstId == marksMaster.StdMstId && r.KtTheory != "0")
                .Select(r => r.SemesterId)
                .ToListAsync();
            bool hasBacklog = backlogSemesters.Any(s => s != null && marksMaster.SemesterId != null && SemesterIds.Compare(s, marksMaster.SemesterId) < 0);

            if (hasBacklog)
            {
                marksMaster.ResultRemark = "RLE";
                marksMaster.CGPI = null;
            }
            else
            {
                var allSems = await _context.StudentsOverallResults
                    .Where(r => r.StdMstId == marksMaster.StdMstId && r.SGPI.HasValue)
                    .ToListAsync();

                decimal totalEarnedGradePoints = 0;
                decimal totalCreditsAllSems = 0;

                foreach (var sem in allSems)
                {
                    if (decimal.TryParse(sem.CreditGradePoint, out var cgp)) totalEarnedGradePoints += cgp;
                    if (decimal.TryParse(sem.Credits, out var c)) totalCreditsAllSems += c;
                }

                if (totalCreditsAllSems > 0)
                {
                    marksMaster.CGPI = Math.Round(totalEarnedGradePoints / totalCreditsAllSems, 2);
                }
                else
                {
                    marksMaster.CGPI = marksMaster.SGPI;
                }

                overallResult.CGPI = marksMaster.CGPI;
            }
        }

        /// <summary>
        /// The grace/ordinance notes shown beside a result: head-level symbols from StudentMarks
        /// plus the subject-level award a combined subject records on StudentSubjectResult.
        /// </summary>
        private static string BuildResultRemarks(MarksMaster mm)
        {
            var notes = new List<string>();

            if (mm.ResultRemark == "RLE") notes.Add("RLE");

            notes.AddRange(mm.StudentMarks?
                .Where(sm => !string.IsNullOrEmpty(sm.Grace))
                .Select(sm => $"{sm.Subject?.SubjectCode}: {sm.Grace}") ?? Enumerable.Empty<string>());

            notes.AddRange(mm.SubjectResults?
                .Where(r => r.GraceApplied > 0)
                .Select(r => $"{r.Subject?.SubjectCode}: {r.GraceApplied}{r.GraceSymbol}") ?? Enumerable.Empty<string>());

            return string.Join(", ", notes);
        }

        private static Task ExecuteActionAsync(IActionHandler handler, MarksMaster marksMaster, Rule rule, RuleAction action, RuleTrace? trace)
        {
            if (trace == null) return handler.ExecuteAsync(marksMaster, action, rule.OrdinanceSymbol);

            var entry = trace.For(rule);
            if (handler is Engine.ActionHandlers.AddGraceHandler grace)
            {
                var graceTrace = new GraceTrace();
                entry.Actions.Add((action, graceTrace));
                return grace.ExecuteAsync(marksMaster, action, rule.OrdinanceSymbol, graceTrace);
            }

            entry.Actions.Add((action, null));
            return handler.ExecuteAsync(marksMaster, action, rule.OrdinanceSymbol);
        }

        /// <summary>Same verdict as <see cref="EvaluateRule"/>, but every condition is evaluated and recorded.</summary>
        private async Task<bool> EvaluateRuleTraced(StudentMaster student, MarksMaster marksMaster, Rule rule, RuleTraceEntry entry)
        {
            var all = true;
            foreach (var condition in rule.Conditions)
            {
                var provider = _registry.GetFactProvider(condition.FactName);
                if (provider == null)
                {
                    throw new InvalidOperationException($"Fact provider for '{condition.FactName}' not found. Rule evaluation aborted.");
                }

                double factValue = await provider.GetValueAsync(student, marksMaster);
                var met = CompareValues(factValue, condition.Operator, condition.Value);
                entry.Conditions.Add(new ConditionTrace
                {
                    FactName = condition.FactName, Operator = condition.Operator, Value = condition.Value, Actual = factValue, Met = met
                });
                all &= met;
            }
            entry.ConditionsMet = all;
            return all;
        }

        private async Task<bool> EvaluateRule(StudentMaster student, MarksMaster marksMaster, Rule rule)
        {
            foreach (var condition in rule.Conditions)
            {
                var provider = _registry.GetFactProvider(condition.FactName);
                if (provider == null)
                {
                    throw new InvalidOperationException($"Fact provider for '{condition.FactName}' not found. Rule evaluation aborted.");
                }

                double factValue = await provider.GetValueAsync(student, marksMaster);
                if (!CompareValues(factValue, condition.Operator, condition.Value))
                {
                    return false;
                }
            }
            return true;
        }



        // Operator vocabulary is shared with exam-assignment eligibility screening --
        // see RuleConditionEvaluator, which owns the comparison.
        private bool CompareValues(double factValue, string op, string targetValueStr)
            => Engine.RuleConditionEvaluator.Compare(factValue, op, targetValueStr);

        public async Task<ResultGridResponseDto> GetResultsAsync(ProcessResultRequest request, Guid collegeId)
        {
            try
            {
                var query = _context.MarksMasters
                    .Include(mm => mm.Student)
                    .Include(mm => mm.StudentMarks)
                        .ThenInclude(sm => sm.Subject)
                    .Include(mm => mm.StudentMarks)
                        .ThenInclude(sm => sm.CreditMaster)
                            .ThenInclude(cm => cm.Credits)
                    .Include(mm => mm.SubjectResults)
                        .ThenInclude(r => r.Subject)
                    .Include(mm => mm.Exam)
                    .AsSplitQuery()
                    .Where(mm => mm.Student != null
                        && mm.Student.CollegeId == collegeId
                        && mm.ExamId == request.ExamId
                        && mm.Pattern == request.Pattern
                        && mm.SemesterId == request.SemId
                        && mm.Exam != null
                        && mm.Exam.CourseId == request.BranchId
                        && !mm.IsDeleted);

                if (request.IsSingleStudent && !string.IsNullOrEmpty(request.StudentId))
                {
                    query = query.Where(mm => mm.StudentID == request.StudentId);
                }

                var marksRecords = await query.ToListAsync();

                // Same key for the dictionary below and for the subject order the client sorts its columns by.
                static string SubjectMarkKey(StudentMarks sm) =>
                    $"{(sm.Subject?.SubjectCode ?? sm.Id.ToString())} - {sm.Subject?.Name ?? "Unknown"}{(string.IsNullOrEmpty(sm.Head) ? string.Empty : $" ({SubjectPassEvaluator.GetHeadLabel(sm)})")}";

                var results = marksRecords.Select(mm => new ResultDataDto
                {
                    StudentId = mm.StudentID ?? mm.Student?.StudentId ?? "N/A",
                    StudentName = mm.Student != null ? StudentNames.Display(mm.Student) : "N/A",
                    SeatNo = mm.SeatNo ?? "N/A",
                    // Combined grace is awarded against the subject total, not onto a head, so it
                    // has to be added back here for the grid to agree with the marksheet.
                    TotalMarks = (mm.StudentMarks?.Sum(sm => sm.Marks ?? 0) ?? 0)
                                 + (mm.SubjectResults?.Sum(r => r.GraceApplied) ?? 0),
                    OutOf = mm.StudentMarks?.Sum(SubjectPassEvaluator.GetHeadOutOf) ?? 0,
                    ResultStatus = mm.OverallRemark ?? "Pending",
                    Sgpi = mm.SGPI ?? 0,
                    Cgpi = mm.CGPI ?? 0,
                    Remarks = BuildResultRemarks(mm),
                    SubjectMarks = mm.StudentMarks?.ToDictionary(
                        SubjectMarkKey,
                        sm => {
                            var markStr = sm.IsAbsent ? "AB" : sm.Marks?.ToString() ?? "0";
                            var symbol = sm.Grace != null ? new string(sm.Grace.Where(c => !char.IsDigit(c)).ToArray()) : "";
                            return $"{markStr}{symbol}/{SubjectPassEvaluator.GetHeadOutOf(sm)}";
                        }
                    ) ?? new Dictionary<string, string>()
                }).ToList();

                foreach(var r in results)
                {
                    if (r.OutOf > 0)
                        r.Percentage = Math.Round((r.TotalMarks / r.OutOf) * 100, 2);
                }

                // Every key used by any row, in subject order (Subject Master order, then code), heads of a subject together.
                var subjectOrder = marksRecords
                    .SelectMany(mm => mm.StudentMarks ?? Enumerable.Empty<StudentMarks>())
                    .GroupBy(SubjectMarkKey)
                    .Select(g => g.First())
                    .InSubjectOrder(sm => sm.Subject?.SortOrder, sm => sm.Subject?.SubjectCode ?? sm.Id.ToString(), sm => sm.Subject?.Name)
                    .ThenBy(sm => string.IsNullOrEmpty(sm.Head) ? string.Empty : SubjectPassEvaluator.GetHeadLabel(sm), StringComparer.OrdinalIgnoreCase)
                    .Select(SubjectMarkKey)
                    .ToList();

                return new ResultGridResponseDto { Success = true, Data = results, SubjectOrder = subjectOrder };
            }
            catch (Exception ex)
            {
                return new ResultGridResponseDto { Success = false, Message = $"Error fetching results: {ExamAPI.Services.Common.SafeError.Message(ex)}" };
            }
        }

        private static Dictionary<string, int> IndexOf(IEnumerable<string> keys)
        {
            var index = new Dictionary<string, int>();
            foreach (var key in keys) index.TryAdd(key, index.Count);
            return index;
        }

        public async Task<byte[]> ExportResultsExcelAsync(ProcessResultRequest request, Guid collegeId)
        {
            var resultsResponse = await GetResultsAsync(request, collegeId);
            if (!resultsResponse.Success || resultsResponse.Data == null) return Array.Empty<byte>();

            var orderIndex = IndexOf(resultsResponse.SubjectOrder);
            var results = resultsResponse.Data.ToList();

            // Gather all subject heads
            var keys = new HashSet<string>();
            foreach (var r in results)
            {
                foreach (var k in r.SubjectMarks.Keys)
                {
                    keys.Add(k);
                }
            }

            var subjectHeads = keys.Select(k => {
                var match = System.Text.RegularExpressions.Regex.Match(k, @"^(.+?)\s*\((.+?)\)$");
                if (match.Success)
                {
                    return new { Key = k, Subject = match.Groups[1].Value, Head = match.Groups[2].Value };
                }
                return new { Key = k, Subject = k, Head = "" };
            }).OrderBy(x => orderIndex.TryGetValue(x.Key, out var i) ? i : int.MaxValue)
              .ThenBy(x => x.Subject, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Head, StringComparer.OrdinalIgnoreCase).ToList();

            var subjectsGrouped = subjectHeads.GroupBy(x => x.Subject)
                .Select(g => new { Subject = g.Key, Heads = g.ToList() })
                .ToList();

            using (var workbook = ExamAPI.Services.Report.ExcelStyles.NewWorkbook())
            {
                var ws = workbook.Worksheets.Add("Results");
                ExamAPI.Services.Report.ExcelStyles.NormalMargins(ws);
                ws.ShowGridLines = true;

                // Thin grey borders on every header and data cell
                var borderColor = XLColor.FromColor(System.Drawing.Color.Gray);

                // Base headers
                ws.Range("A1:A2").Merge();
                ws.Cell("A1").Value = "Seat No";
                ws.Range("B1:B2").Merge();
                ws.Cell("B1").Value = "Student ID";
                ws.Range("C1:C2").Merge();
                ws.Cell("C1").Value = "Student Name";

                int col = 4;
                foreach (var group in subjectsGrouped)
                {
                    int startCol = col;
                    int endCol = col + group.Heads.Count - 1;

                    if (startCol == endCol)
                    {
                        ws.Cell(1, startCol).Value = group.Subject;
                    }
                    else
                    {
                        ws.Range(1, startCol, 1, endCol).Merge();
                        ws.Cell(1, startCol).Value = group.Subject;
                    }

                    for (int i = 0; i < group.Heads.Count; i++)
                    {
                        ws.Cell(2, col + i).Value = string.IsNullOrEmpty(group.Heads[i].Head) ? "-" : group.Heads[i].Head;
                    }
                    col += group.Heads.Count;
                }

                // Footer headers
                ws.Range(1, col, 2, col).Merge();
                ws.Cell(1, col).Value = "Total";

                ws.Range(1, col + 1, 2, col + 1).Merge();
                ws.Cell(1, col + 1).Value = "%";

                ws.Range(1, col + 2, 2, col + 2).Merge();
                ws.Cell(1, col + 2).Value = "SGPI";

                ws.Range(1, col + 3, 2, col + 3).Merge();
                ws.Cell(1, col + 3).Value = "CGPI";

                ws.Range(1, col + 4, 2, col + 4).Merge();
                ws.Cell(1, col + 4).Value = "Result";

                ws.Range(1, col + 5, 2, col + 5).Merge();
                ws.Cell(1, col + 5).Value = "Remarks";

                int totalCols = col + 5;

                // Style the header cells (bold, centered, with borders, no fill colors)
                var headerRange = ws.Range(1, 1, 2, totalCols);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                ExamAPI.Services.Report.ExcelStyles.ThinBorders(headerRange.Style, borderColor);

                // Write rows
                int rowIdx = 3;
                foreach (var r in results)
                {
                    ws.Cell(rowIdx, 1).Value = r.SeatNo;
                    ws.Cell(rowIdx, 2).Value = r.StudentId;
                    ws.Cell(rowIdx, 3).Value = r.StudentName;
                    ws.Cell(rowIdx, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                    int cIdx = 4;
                    foreach (var sh in subjectHeads)
                    {
                        ws.Cell(rowIdx, cIdx).Value = r.SubjectMarks.TryGetValue(sh.Key, out var val) ? val : "-";
                        ws.Cell(rowIdx, cIdx).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        cIdx++;
                    }

                    ws.Cell(rowIdx, cIdx).Value = r.TotalMarks;
                    ws.Cell(rowIdx, cIdx + 1).Value = (double)(r.Percentage / 100.0m);
                    ws.Cell(rowIdx, cIdx + 1).Style.NumberFormat.NumberFormatId = 10; // built-in 0.00%
                    ws.Cell(rowIdx, cIdx + 2).Value = r.Sgpi;
                    ws.Cell(rowIdx, cIdx + 3).Value = r.Cgpi;
                    ws.Cell(rowIdx, cIdx + 4).Value = r.ResultStatus;
                    ws.Cell(rowIdx, cIdx + 5).Value = r.Remarks;

                    // Apply horizontal alignment
                    ws.Cell(rowIdx, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Cell(rowIdx, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(rowIdx, cIdx, rowIdx, cIdx + 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Cell(rowIdx, cIdx + 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                    // Apply borders
                    ExamAPI.Services.Report.ExcelStyles.ThinBorders(ws.Range(rowIdx, 1, rowIdx, totalCols).Style, borderColor);

                    rowIdx++;
                }

                // Autofit columns, then add padding to the widths
                ExamAPI.Services.Report.ExcelStyles.AutoFit(ws, 1, totalCols, 1, rowIdx - 1);
                for (int c = 1; c <= totalCols; c++)
                {
                    ExamAPI.Services.Report.ExcelStyles.SetWidth(ws.Column(c), ExamAPI.Services.Report.ExcelStyles.StoredWidth(ws.Column(c)) + 3);
                }

                return ExamAPI.Services.Report.ExcelStyles.ToBytes(workbook);
            }
        }

        private static void ResetAppliedGrace(StudentMarks sm)
        {
            // If RawMarks is null but Marks has a value (old data), migrate it once
            if (!sm.RawMarks.HasValue && sm.Marks.HasValue && !sm.IsAbsent)
            {
                var previousGrace = ExtractGraceMarks(sm.Grace);
                var previousResolution = sm.Resolution ?? 0;
                sm.RawMarks = Math.Max(0, sm.Marks.Value - previousGrace - previousResolution);
            }

            // Both ordinance grace and resolution are derived on every run: resolution from
            // ResolutionMaster (see ResolutionDerivation), grace from the rules.
            ResolutionDerivation.ResetToRaw(sm);
        }

        private static int ExtractGraceMarks(string? grace)
        {
            if (string.IsNullOrWhiteSpace(grace)) return 0;

            var total = 0;
            var current = string.Empty;
            foreach (var ch in grace)
            {
                if (char.IsDigit(ch))
                {
                    current += ch;
                    continue;
                }

                if (current.Length > 0 && int.TryParse(current, out var value))
                {
                    total += value;
                    current = string.Empty;
                }
            }

            if (current.Length > 0 && int.TryParse(current, out var finalValue))
            {
                total += finalValue;
            }

            return total;
        }

        private static bool IsRuleSetForExamType(string? ruleSetName, string? examType)
        {
            var ruleSetKey = NormalizeKey(ruleSetName);
            var examTypeKey = NormalizeKey(examType);

            if (string.IsNullOrWhiteSpace(ruleSetKey) || string.IsNullOrWhiteSpace(examTypeKey))
            {
                return false;
            }

            return ruleSetKey == examTypeKey || ruleSetKey.StartsWith(examTypeKey);
        }

        private static string NormalizeKey(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        }

        public async Task<byte[]> ExportResultsPdfAsync(ProcessResultRequest request, Guid collegeId)
        {
            var resultsResponse = await GetResultsAsync(request, collegeId);
            if (!resultsResponse.Success || resultsResponse.Data == null) return Array.Empty<byte>();

            var results = resultsResponse.Data.ToList();
            if (!results.Any()) return Array.Empty<byte>();

            var pdfOrderIndex = IndexOf(resultsResponse.SubjectOrder);
            var subjectIds = results.SelectMany(r => r.SubjectMarks.Keys).Distinct()
                .OrderBy(id => pdfOrderIndex.TryGetValue(id, out var i) ? i : int.MaxValue)
                .ThenBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();

            var pdf = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20, Unit.Point);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(9).FontFamily(Fonts.Arial));

                    page.Header().Element(header =>
                    {
                        header.AlignCenter().Text("Overall Result Report").FontSize(16).SemiBold();
                    });

                    page.Content().Element(content =>
                    {
                        var headerStyle = TextStyle.Default.FontSize(7).Bold().FontColor(Colors.Black);
                        var cellStyle = TextStyle.Default.FontSize(7).FontColor(Colors.Black);
                        var pdfBorderColor = QuestPDF.Infrastructure.Color.FromHex("#CBD5E1");
                        var pdfHeaderBgColor = QuestPDF.Infrastructure.Color.FromHex("#F1F5F9");

                        Action<IContainer, string, bool, string> writeCell = (cellContainer, text, isHeader, align) =>
                        {
                            var cell = cellContainer
                                .Border(0.5f)
                                .BorderColor(pdfBorderColor)
                                .PaddingVertical(4)
                                .PaddingHorizontal(3);

                            if (isHeader)
                            {
                                cell = cell.Background(pdfHeaderBgColor);
                            }

                            if (align == "center")
                            {
                                cell.AlignCenter().Text(text).Style(isHeader ? headerStyle : cellStyle);
                            }
                            else if (align == "right")
                            {
                                cell.AlignRight().Text(text).Style(isHeader ? headerStyle : cellStyle);
                            }
                            else
                            {
                                cell.AlignLeft().Text(text).Style(isHeader ? headerStyle : cellStyle);
                            }
                        };

                        content.PaddingVertical(10).Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(1.8f); // Seat No
                                columns.RelativeColumn(2.2f); // Student ID
                                columns.RelativeColumn(4.0f); // Student Name
                                foreach (var id in subjectIds) columns.RelativeColumn(1.5f); // Subject columns
                                columns.RelativeColumn(1.2f); // Total
                                columns.RelativeColumn(1.2f); // OutOf
                                columns.RelativeColumn(1.2f); // %
                                columns.RelativeColumn(1.0f); // SGPI
                                columns.RelativeColumn(1.0f); // CGPI
                                columns.RelativeColumn(1.6f); // Result
                            });

                            table.Header(header =>
                            {
                                writeCell(header.Cell(), "Seat No", true, "center");
                                writeCell(header.Cell(), "Student ID", true, "center");
                                writeCell(header.Cell(), "Student Name", true, "left");
                                foreach (var id in subjectIds)
                                {
                                    // Wrap subject codes by changing space before head to newline
                                    var displayId = id.Replace(" (", "\n(");
                                    writeCell(header.Cell(), displayId, true, "center");
                                }
                                writeCell(header.Cell(), "Total", true, "center");
                                writeCell(header.Cell(), "OutOf", true, "center");
                                writeCell(header.Cell(), "%", true, "center");
                                writeCell(header.Cell(), "SGPI", true, "center");
                                writeCell(header.Cell(), "CGPI", true, "center");
                                writeCell(header.Cell(), "Result", true, "center");
                            });

                            foreach (var r in results)
                            {
                                writeCell(table.Cell(), r.SeatNo, false, "center");
                                writeCell(table.Cell(), r.StudentId, false, "center");
                                writeCell(table.Cell(), r.StudentName, false, "left");
                                foreach (var id in subjectIds)
                                {
                                    var val = r.SubjectMarks.ContainsKey(id) ? r.SubjectMarks[id] : "-";
                                    writeCell(table.Cell(), val, false, "center");
                                }
                                writeCell(table.Cell(), r.TotalMarks.ToString(), false, "center");
                                writeCell(table.Cell(), r.OutOf.ToString(), false, "center");
                                writeCell(table.Cell(), r.Percentage.ToString("0.00"), false, "center");
                                writeCell(table.Cell(), r.Sgpi.ToString("0.00"), false, "center");
                                writeCell(table.Cell(), r.Cgpi.ToString("0.00"), false, "center");
                                writeCell(table.Cell(), r.ResultStatus, false, "center");
                            }
                        });
                    });

                    page.Footer().AlignCenter().Text(x =>
                    {
                        x.Span("Page ");
                        x.CurrentPageNumber();
                        x.Span(" of ");
                        x.TotalPages();
                    });
                });
            });

            return pdf.GeneratePdf();
        }
    }
}
