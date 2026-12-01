using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ExamAPI.Data;
using ExamAPI.DTOs;
using ExamAPI.Models;
using ExamAPI.Services.Common;
using ExamAPI.Services.Result;
using ExamAPI.Services.Result.Engine;
using Microsoft.EntityFrameworkCore;

namespace ExamAPI.Services.Ordinance
{
    /// <summary>The preview answer plus whether a missing exam/student should surface as 404.</summary>
    public sealed record OrdinancePreviewOutcome(bool NotFound, ApiResponseDto<OrdinancePreviewDto> Response);

    public interface IOrdinancePreviewService
    {
        /// <summary>
        /// What the college's CURRENT saved rules do to one student of one exam. Nothing is saved.
        /// </summary>
        Task<OrdinancePreviewOutcome> PreviewAsync(Guid examId, string? seatNo, Guid collegeId);
    }

    /// <summary>
    /// "Test on a student". Loads the student's marks detached (AsNoTracking), runs the very same pipeline as
    /// result processing in memory -- once without rules ("before"), once with the saved rules ("after") --
    /// and never calls SaveChanges, so it behaves the same on SQL Server and the InMemory provider.
    /// </summary>
    public class OrdinancePreviewService : IOrdinancePreviewService
    {
        private readonly ApplicationDbContext _context;
        private readonly EngineRegistry _registry;
        private readonly ResultService _results;

        public OrdinancePreviewService(ApplicationDbContext context, EngineRegistry registry)
        {
            _context = context;
            _registry = registry;
            _results = new ResultService(context, registry);
        }

        private static OrdinancePreviewOutcome Fail(string message, bool notFound = false) =>
            new(notFound, new ApiResponseDto<OrdinancePreviewDto> { Success = false, Message = message });

        public async Task<OrdinancePreviewOutcome> PreviewAsync(Guid examId, string? seatNo, Guid collegeId)
        {
            try
            {
                var seat = seatNo?.Trim();
                if (string.IsNullOrEmpty(seat)) return Fail("Enter a seat number.");

                var exam = await _context.Exams.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.ExamId == examId && e.CollegeId == collegeId && !e.IsDeleted);
                if (exam == null) return Fail("Exam not found.", notFound: true);

                var mm = await _context.MarksMasters.AsNoTrackingWithIdentityResolution()
                    .Include(m => m.Student)
                    .Include(m => m.StudentMarks!).ThenInclude(sm => sm.Subject)
                    .Include(m => m.StudentMarks!).ThenInclude(sm => sm.CreditMaster).ThenInclude(cm => cm!.Credits)
                    .Include(m => m.SubjectResults)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(m => m.ExamId == examId && m.SeatNo == seat && !m.IsDeleted
                        && m.Student != null && m.Student.CollegeId == collegeId);
                if (mm == null) return Fail($"No student with seat number {seat} in this exam.", notFound: true);

                if (mm.StudentMarks == null || mm.StudentMarks.Count == 0)
                    return Fail("This student has no marks entered for this exam.");
                if (mm.StudentMarks.Any(sm => sm.Marks == null && !sm.IsAbsent))
                    return Fail("Marks entry is incomplete for this student. Complete marks entry first.");

                var ruleSet = await _results.FindRuleSetAsync(mm.Pattern, exam, includeDisabledRules: true);
                if (ruleSet == null)
                    return Fail($"No active rule set found for pattern '{mm.Pattern}' and exam type '{exam.ExamType}'.");

                var resolutionRows = await _context.Resolution.AsNoTracking()
                    .Where(r => r.ExamID == examId && !r.IsDeleted).ToListAsync();
                var limits = ResolutionDerivation.ParseLimits(resolutionRows);

                var allRules = (ruleSet.Rules ?? new List<Rule>()).OrderBy(r => r.Priority).ToList();
                var enabled = allRules.Where(r => r.IsEnabled).ToList();

                // Before: raw marks + resolution (^), no rules.
                await _results.DryRunAsync(mm, Array.Empty<Rule>(), ruleSet.GradeMaster, limits, null);
                var before = Capture(mm);

                // Facts for rules that never get evaluated below (disabled / after a "stop"), against the before state.
                var idleFacts = new Dictionary<RuleCondition, double>();
                foreach (var rule in allRules.Where(r => r.Conditions != null))
                    foreach (var c in rule.Conditions!)
                    {
                        var provider = _registry.GetFactProvider(c.FactName ?? "");
                        idleFacts[c] = provider == null ? 0 : await provider.GetValueAsync(mm.Student, mm);
                    }

                // After: with the saved (enabled) rules, recording what each rule did.
                var trace = new RuleTrace();
                await _results.DryRunAsync(mm, enabled, ruleSet.GradeMaster, limits, trace);

                return new OrdinancePreviewOutcome(false, new ApiResponseDto<OrdinancePreviewDto>
                {
                    Success = true,
                    Message = "Preview ready. Nothing was saved.",
                    Data = new OrdinancePreviewDto
                    {
                        SeatNo = mm.SeatNo ?? seat,
                        StudentName = FullName(mm.Student!),
                        ExamName = exam.Name,
                        RuleSetName = ruleSet.Name,
                        ResultBefore = before.Result,
                        ResultAfter = mm.OverallRemark ?? "",
                        SgpiAfter = mm.SGPI,
                        Subjects = BuildSubjects(mm, before),
                        Rules = allRules.Select(r => BuildRule(r, trace, idleFacts)).ToList()
                    }
                });
            }
            catch (Exception ex)
            {
                return Fail($"Could not test this student: {SafeError.Message(ex)}");
            }
        }

        // ------------------------------------------------------------------ snapshots

        private sealed record Snapshot(Dictionary<Guid, int?> Marks, Dictionary<Guid, bool> Passed, string Result);

        private static Snapshot Capture(MarksMaster mm) => new(
            mm.StudentMarks!.ToDictionary(sm => sm.Id, sm => sm.Marks),
            (mm.SubjectResults ?? new List<StudentSubjectResult>()).ToDictionary(r => r.SubjectId, r => r.IsPassed),
            mm.OverallRemark ?? "");

        private static string FullName(StudentMaster s) =>
            string.Join(" ", new[] { s.FirstName, s.MiddleName, s.LastName }.Where(p => !string.IsNullOrWhiteSpace(p)));

        private static List<PreviewSubjectDto> BuildSubjects(MarksMaster mm, Snapshot before)
        {
            var list = new List<PreviewSubjectDto>();
            foreach (var group in mm.StudentMarks!.GroupBy(sm => sm.SubjectId).Where(g => g.Key.HasValue))
            {
                var first = group.First();
                var result = mm.SubjectResults?.FirstOrDefault(r => r.SubjectId == group.Key);
                var combined = SubjectPassEvaluator.IsCombined(first.CreditMaster);
                list.Add(new PreviewSubjectDto
                {
                    Code = first.Subject?.SubjectCode ?? "",
                    Name = first.Subject?.Name ?? "",
                    PassingStrategy = combined ? PassingStrategies.Combined : PassingStrategies.HeadWise,
                    PassedBefore = before.Passed.TryGetValue(group.Key!.Value, out var pb) && pb,
                    PassedAfter = result?.IsPassed ?? false,
                    GraceSymbol = result is { GraceApplied: > 0 } ? $"{result.GraceApplied}{result.GraceSymbol}" : null,
                    Heads = group.OrderBy(sm => sm.Head, StringComparer.OrdinalIgnoreCase).Select(sm => new PreviewHeadDto
                    {
                        Head = sm.Head ?? "",
                        Label = SubjectPassEvaluator.GetHeadLabel(sm),
                        OutOf = SubjectPassEvaluator.GetHeadOutOf(sm),
                        Pass = SubjectPassEvaluator.GetHeadPass(sm),
                        MarksBefore = before.Marks.TryGetValue(sm.Id, out var mb) ? mb : null,
                        MarksAfter = sm.Marks,
                        Absent = sm.IsAbsent,
                        Grace = string.IsNullOrWhiteSpace(sm.Grace) ? null : sm.Grace
                    }).ToList()
                });
            }
            return list.OrderBy(s => s.Code, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ------------------------------------------------------------------ rules

        private static PreviewRuleDto BuildRule(Rule rule, RuleTrace trace, Dictionary<RuleCondition, double> idleFacts)
        {
            var dto = new PreviewRuleDto
            {
                RuleId = rule.RuleId, Name = rule.Name, Priority = rule.Priority,
                Symbol = rule.OrdinanceSymbol, Enabled = rule.IsEnabled
            };

            var entry = rule.IsEnabled ? trace.Entries.FirstOrDefault(e => ReferenceEquals(e.Rule, rule)) : null;
            var traced = entry != null && entry.Conditions.Count > 0
                ? entry.Conditions.Select(c => (FactName: c.FactName, Operator: c.Operator, Value: c.Value, Actual: c.Actual, Met: c.Met)).ToList()
                : (rule.Conditions ?? new List<RuleCondition>()).Select(c =>
                  {
                      var actual = idleFacts.TryGetValue(c, out var a) ? a : 0;
                      return (FactName: c.FactName, Operator: c.Operator, Value: c.Value, Actual: actual, Met: RuleConditionEvaluator.Compare(actual, c.Operator, c.Value));
                  }).ToList();

            foreach (var (fact, op, value, actual, met) in traced)
            {
                dto.Conditions.Add(new PreviewConditionDto
                {
                    Label = OrdinanceService.GetFactDetail(fact).Label, ValueKind = OrdinanceService.GetFactDetail(fact).ValueKind,
                    Operator = op, Value = value, Actual = actual, Met = met
                });
            }

            if (!rule.IsEnabled) { dto.Effect = "Disabled"; return dto; }

            if (entry == null) { dto.Effect = "Not checked"; return dto; }

            if (entry.SkippedByStop)
            {
                dto.Effect = $"Not checked: the rule '{entry.StoppedBy}' already applied and stops the rest";
                return dto;
            }

            if (!entry.ConditionsMet)
            {
                var unmet = traced.First(c => !c.Met);
                dto.Effect = $"Not applied: {Need(unmet.FactName, unmet.Operator, unmet.Value, unmet.Actual)}";
                return dto;
            }

            if (entry.Actions.Count == 0)
            {
                dto.Applied = true;
                dto.Effect = "The conditions are met, but this rule has no actions";
                return dto;
            }

            var done = new List<string>();
            var failed = new List<string>();
            var allOrNothing = false;
            foreach (var (action, grace) in entry.Actions)
            {
                if (grace == null)
                {
                    var label = OrdinanceService.GetActionDetail(action.ActionType ?? "").Label;
                    done.Add(string.IsNullOrWhiteSpace(action.Target) ? label : $"{label} ({action.Target})");
                    continue;
                }

                allOrNothing |= grace.AllOrNothing;
                if (grace.Given.Count > 0)
                {
                    var text = "Gave " + string.Join(", ", grace.Given);
                    if (grace.Skipped.Count > 0) text += $" (not given: {string.Join("; ", grace.Skipped)})";
                    done.Add(text);
                }
                else
                {
                    failed.Add(grace.Reason ?? (grace.Skipped.Count > 0
                        ? string.Join("; ", grace.Skipped)
                        : "no failing head/subject to give grace to"));
                }
            }

            if (done.Count > 0)
            {
                dto.Applied = true;
                dto.Effect = string.Join("; ", done);
            }
            else
            {
                dto.Effect = (allOrNothing ? "Not applied (all or nothing): " : "Not applied: ") + string.Join("; ", failed);
            }
            return dto;
        }

        private static string Need(string fact, string op, string value, double actual)
        {
            var detail = OrdinanceService.GetFactDetail(fact);
            var yesNo = detail.ValueKind == "yesno";
            string Show(double v) => yesNo ? (v != 0 ? "yes" : "no") : v.ToString("0.##", CultureInfo.InvariantCulture);
            var target = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ? Show(t) : value;

            var need = op switch
            {
                "==" or "Equals" => $"needs to be {target}",
                "!=" or "NotEquals" => $"must not be {target}",
                ">" or "GreaterThan" => $"needs to be more than {target}",
                ">=" or "GreaterOrEqual" or "GreaterThanOrEqual" => $"needs to be at least {target}",
                "<" or "LessThan" => $"needs to be less than {target}",
                "<=" or "LessOrEqual" or "LessThanOrEqual" => $"needs to be at most {target}",
                _ => $"does not meet {op} {target}"
            };
            return $"{detail.Label} is {Show(actual)}, {need}";
        }
    }
}
