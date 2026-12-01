using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ExamAPI.Models;

namespace ExamAPI.Services.Result.Engine.ActionHandlers
{
    public class AddGraceHandler : IActionHandler
    {
        public string ActionType => "AddGrace";

        /// <summary>Resolution symbol written by marks entry (see ResultService.RESOLUTION_SYMBOL).</summary>
        private const string ResolutionSymbol = "^";

        /// <summary>StudentSubjectResult.GraceSymbol is [MaxLength(10)].</summary>
        private const int GraceSymbolMaxLength = 10;

        /// <summary>
        /// One thing grace can be spent on: a single failing head (head-wise subject) or a whole
        /// failing subject (combined), where the award lands on the subject result instead.
        /// </summary>
        private sealed record GraceTarget(int Required, int UnitOutOf, StudentMarks? Head, StudentSubjectResult? SubjectResult, bool Uncurable = false);

        private sealed class ChartRow
        {
            public decimal? UpTo { get; set; }
            public decimal Marks { get; set; }
        }

        public Task ExecuteAsync(MarksMaster marksMaster, RuleAction action, string? symbol)
            => ExecuteAsync(marksMaster, action, symbol, null);

        /// <summary>
        /// Same as the interface method; <paramref name="trace"/> (null in normal processing) records what
        /// was given and, when nothing was, why -- used only by the "test on a student" preview.
        /// </summary>
        public Task ExecuteAsync(MarksMaster marksMaster, RuleAction action, string? symbol, GraceTrace? trace)
        {
            if (marksMaster.StudentMarks == null) return Task.CompletedTask;

            // A configured chart that cannot be read grants nothing; it must never throw.
            List<ChartRow>? chart = null;
            if (!string.IsNullOrWhiteSpace(action.GraceChart))
            {
                chart = ParseChart(action.GraceChart);
                if (chart == null)
                {
                    if (trace != null) { trace.AllOrNothing = action.AllOrNothing; trace.Reason = "the grace chart on this rule could not be read"; }
                    return Task.CompletedTask;
                }
            }

            var allOrNothing = action.AllOrNothing;
            var targets = BuildGraceTargets(marksMaster, action, allOrNothing)
                .OrderBy(target => target.Required)
                .ToList();

            // The pool comes from MaxLimit; Param1Value is the legacy fallback. OrdinanceService
            // refuses to save an AddGrace rule whose pool would be zero.
            decimal totalGraceAvailable = action.MaxLimit ?? action.Param1Value ?? 0;
            var maxTargetCount = action.MaxTargetCount.GetValueOrDefault();
            var aggregateOutOf = marksMaster.StudentMarks.Sum(SubjectPassEvaluator.GetHeadOutOf);

            if (trace != null) trace.AllOrNothing = allOrNothing;

            if (allOrNothing)
            {
                // Plan first, mutate only when every failing unit in scope can be cured.
                if (targets.Count == 0) { if (trace != null) trace.Reason = NoTargetsReason; return Task.CompletedTask; }
                if (maxTargetCount > 0 && targets.Count > maxTargetCount)
                {
                    if (trace != null) trace.Reason = $"{targets.Count} heads/subjects are failing, the most allowed is {maxTargetCount}";
                    return Task.CompletedTask;
                }
                if (targets.Any(t => t.Uncurable))
                {
                    if (trace != null) trace.Reason = $"{LabelOf(marksMaster, targets.First(t => t.Uncurable))} is absent or already resolved (^), so it cannot be given grace";
                    return Task.CompletedTask;
                }
                if (targets.Sum(t => (decimal)t.Required) > totalGraceAvailable)
                {
                    if (trace != null) trace.Reason = $"together they need {targets.Sum(t => t.Required)} marks, the total limit is {totalGraceAvailable}";
                    return Task.CompletedTask;
                }
                if (targets.Any(t => t.Required > PerUnitLimit(action, chart, aggregateOutOf, t.UnitOutOf)))
                {
                    if (trace != null)
                    {
                        var worst = targets
                            .Where(t => t.Required > PerUnitLimit(action, chart, aggregateOutOf, t.UnitOutOf))
                            .OrderByDescending(t => t.Required).First();
                        trace.Reason = $"{LabelOf(marksMaster, worst)} needs {worst.Required} marks, the limit is {PerUnitLimit(action, chart, aggregateOutOf, worst.UnitOutOf):0.##} per head/subject";
                    }
                    return Task.CompletedTask;
                }

                foreach (var target in targets)
                {
                    if (ApplyGrace(target, symbol)) trace?.Given.Add($"{target.Required}{symbol} to {LabelOf(marksMaster, target)}");
                }
                return Task.CompletedTask;
            }

            if (targets.Count == 0 && trace != null) trace.Reason = NoTargetsReason;

            var appliedTargetCount = 0;

            foreach (var target in targets)
            {
                if (totalGraceAvailable <= 0)
                {
                    trace?.Skipped.Add($"{LabelOf(marksMaster, target)} needs {target.Required} marks, but the total grace limit is used up");
                    continue;
                }
                if (maxTargetCount > 0 && appliedTargetCount >= maxTargetCount)
                {
                    trace?.Skipped.Add($"{LabelOf(marksMaster, target)}: grace already given to the most heads/subjects allowed ({maxTargetCount})");
                    continue;
                }

                decimal allowedForThisSubject = PerUnitLimit(action, chart, aggregateOutOf, target.UnitOutOf);
                allowedForThisSubject = Math.Min(allowedForThisSubject, totalGraceAvailable);

                if (target.Required <= allowedForThisSubject)
                {
                    // The pool and the target count are spent only when the grace actually landed.
                    if (!ApplyGrace(target, symbol)) continue;
                    totalGraceAvailable -= target.Required;
                    appliedTargetCount++;
                    trace?.Given.Add($"{target.Required}{symbol} to {LabelOf(marksMaster, target)}");
                }
                else
                {
                    trace?.Skipped.Add($"{LabelOf(marksMaster, target)} needs {target.Required} marks, the limit is {allowedForThisSubject:0.##} per head/subject");
                }
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// Per-unit cap: the chart value for the unit's out-of when a chart is set (further capped
        /// by Param1/Param2 only when Param1Type is set), otherwise the Param1/Param2 limits.
        /// </summary>
        private static decimal PerUnitLimit(RuleAction action, List<ChartRow>? chart, int aggregateOutOf, int unitOutOf)
        {
            decimal ParamLimit() => CalculateAllowedGrace(
                action.CalculationMode,
                CalculateActionLimit(action.Param1Type, action.Param1Value, aggregateOutOf, unitOutOf, false, action.Expression),
                CalculateActionLimit(action.Param2Type, action.Param2Value, aggregateOutOf, unitOutOf, true, action.Expression));

            if (chart == null) return ParamLimit();

            var chartLimit = ChartLimit(chart, unitOutOf);
            return string.IsNullOrWhiteSpace(action.Param1Type) ? chartLimit : Math.Min(chartLimit, ParamLimit());
        }

        private static List<ChartRow>? ParseChart(string json)
        {
            try
            {
                var rows = System.Text.Json.JsonSerializer.Deserialize<List<ChartRow>>(
                    json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return rows == null || rows.Count == 0 || rows.Any(r => r == null) ? null : rows;
            }
            catch
            {
                return null;
            }
        }

        private static decimal ChartLimit(List<ChartRow> chart, int outOf)
        {
            if (outOf <= 0) return 0;
            var bounded = chart.Where(r => r.UpTo.HasValue).OrderBy(r => r.UpTo!.Value).FirstOrDefault(r => r.UpTo!.Value >= outOf);
            if (bounded != null) return bounded.Marks;
            return chart.FirstOrDefault(r => !r.UpTo.HasValue)?.Marks ?? 0;
        }

        private static IEnumerable<GraceTarget> BuildGraceTargets(MarksMaster marksMaster, RuleAction action, bool includeUncurable)
        {
            // The same parser assignment uses, so a head-named target ("ESE") matches the printed
            // HeadType label as well as the positional key. Keyword targets keep their meaning:
            // FailingHeads / FailingSubjects / All / empty select every failing head.
            var spec = HeadTargetSpec.Parse(action.Target);

            // Grace only ever lands on failing work, so a scope that excludes failing subjects
            // (e.g. "PassingSubjects") selects nothing.
            if (!spec.MatchesStatus("FAILED")) yield break;

            foreach (var group in marksMaster.StudentMarks!.GroupBy(sm => sm.SubjectId))
            {
                var verdict = SubjectPassEvaluator.Evaluate(group);

                if (verdict.IsCombined)
                {
                    // The deficit is a property of the subject, so head-specific targeting has
                    // nothing to select; only an all-heads rule can grace a combined subject.
                    if (spec.RestrictsHeads || verdict.IsPassed) continue;

                    var subjectResult = marksMaster.SubjectResults?.FirstOrDefault(r => r.SubjectId == group.Key);

                    // Absence (all or partial) is the result for that subject, and resolution (^)
                    // is the remedy for the heads it touched: neither can be graced. An
                    // all-or-nothing action still counts them as failing units it cannot cure.
                    if (subjectResult == null || group.Any(sm => sm.IsAbsent) || group.Any(IsResolved))
                    {
                        if (includeUncurable) yield return new GraceTarget(verdict.Deficit, verdict.OutOfTotal, null, subjectResult, true);
                        continue;
                    }

                    // The verdict reads StudentMarks only, so grace an earlier action already
                    // awarded is not in it. Only the deficit still standing is up for grace.
                    var remaining = verdict.Deficit - subjectResult.GraceApplied;
                    if (remaining <= 0) continue;

                    yield return new GraceTarget(remaining, verdict.OutOfTotal, null, subjectResult);
                    continue;
                }

                foreach (var sm in group.Where(sm => includeUncurable
                    ? (sm.IsAbsent || !SubjectPassEvaluator.IsHeadPassed(sm))
                    : (sm.Marks.HasValue && !SubjectPassEvaluator.IsHeadPassed(sm))))
                {
                    if (!spec.MatchesHead(sm)) continue;

                    // A resolved or absent head is skipped; the subject's other heads stay eligible.
                    // An all-or-nothing action still counts it as a failing unit it cannot cure.
                    if (IsResolved(sm) || (includeUncurable && (sm.IsAbsent || !sm.Marks.HasValue)))
                    {
                        if (includeUncurable)
                            yield return new GraceTarget(Math.Max(0, SubjectPassEvaluator.GetHeadPass(sm) - (sm.Marks ?? 0)), SubjectPassEvaluator.GetHeadOutOf(sm), sm, null, true);
                        continue;
                    }

                    var required = SubjectPassEvaluator.GetHeadPass(sm) - (sm.Marks ?? 0);
                    yield return new GraceTarget(required, SubjectPassEvaluator.GetHeadOutOf(sm), sm, null);
                }
            }
        }

        private const string NoTargetsReason = "no failing head/subject to give grace to";

        /// <summary>"CSC601 ESE" for a head, "CSC601" for a whole combined subject. Display only (preview trace).</summary>
        private static string LabelOf(MarksMaster marksMaster, GraceTarget target)
        {
            if (target.Head is StudentMarks head)
                return $"{head.Subject?.SubjectCode} {SubjectPassEvaluator.GetHeadLabel(head)}".Trim();

            var subjectId = target.SubjectResult?.SubjectId;
            var code = marksMaster.StudentMarks?.FirstOrDefault(sm => sm.SubjectId == subjectId)?.Subject?.SubjectCode;
            return string.IsNullOrWhiteSpace(code) ? "this subject" : code;
        }

        /// <summary>True when marks entry resolved (^) this head, by amount or by the symbol.</summary>
        private static bool IsResolved(StudentMarks sm) =>
            (sm.Resolution ?? 0) > 0 || (sm.Grace?.Contains(ResolutionSymbol) ?? false);

        /// <summary>Returns false, changing nothing, when the target must not take grace.</summary>
        private static bool ApplyGrace(GraceTarget target, string? symbol)
        {
            if (target.Head is StudentMarks sm)
            {
                // Never overwrite a resolution (^): the symbol would vanish from every report.
                if (IsResolved(sm)) return false;

                sm.Marks = (sm.RawMarks ?? 0) + (sm.Resolution ?? 0) + target.Required;
                sm.Grace = target.Required.ToString() + (symbol ?? string.Empty);
                return true;
            }

            // Combined: accumulate, so a second rule that legitimately adds more keeps the first award.
            var result = target.SubjectResult!;
            result.GraceApplied += target.Required;
            result.GraceSymbol = MergeSymbols(result.GraceSymbol, symbol);
            return true;
        }

        private static string? MergeSymbols(string? existing, string? added)
        {
            if (string.IsNullOrEmpty(added)) return existing;
            if (string.IsNullOrEmpty(existing)) return added;
            if (existing.Contains(added)) return existing;

            var merged = existing + added;
            return merged.Length <= GraceSymbolMaxLength ? merged : merged[..GraceSymbolMaxLength];
        }

        /// <summary>
        /// Resolves one of the action's two limits. <paramref name="unitOutOf"/> is the out-of of
        /// whatever is being graced -- the head for a head-wise subject, the whole subject for a
        /// combined one.
        /// </summary>
        private static decimal CalculateActionLimit(string? paramType, decimal? value, int aggregateOutOf, int unitOutOf, bool blankMeansUnlimited, string? expressionStr = null)
        {
            var normalizedType = NormalizeKey(paramType);

            // An explicit "None" means "no cap from this parameter" in either slot. A blank type
            // is read that way only for the second parameter; a blank first parameter still
            // yields 0 so a half-configured rule grants nothing.
            if (normalizedType == "NONE") return decimal.MaxValue;
            if (string.IsNullOrEmpty(normalizedType))
            {
                return blankMeansUnlimited ? decimal.MaxValue : 0;
            }

            if (!string.IsNullOrEmpty(expressionStr))
            {
                try
                {
                    var ncalcExpr = new NCalc.Expression(expressionStr);
                    ncalcExpr.Parameters["SubjectOutOf"] = (double)unitOutOf;
                    ncalcExpr.Parameters["AggregateOutOf"] = (double)aggregateOutOf;
                    ncalcExpr.Parameters["ParamValue"] = (double)(value ?? 0);

                    var result = ncalcExpr.Evaluate();
                    return Convert.ToDecimal(result);
                }
                catch
                {
                    // Fallback to standard logic if expression fails
                }
            }

            var rawValue = value ?? 0;
            return normalizedType switch
            {
                "PERCENTOFAGGREGATE" => aggregateOutOf * rawValue / 100,
                "PERCENTOFSUBJECT" => unitOutOf * rawValue / 100,
                _ => rawValue
            };
        }

        private static decimal CalculateAllowedGrace(string? calculationMode, decimal limit1, decimal limit2)
        {
            var mode = NormalizeKey(calculationMode);
            return mode switch
            {
                "MINOF" => Math.Min(limit1, limit2),
                "MAXOF" => Math.Max(limit1, limit2),
                "FIXED" => limit1,
                "PERCENTOFSUBJECT" or "PERCENTOFAGGREGATE" => limit1,
                _ => limit1
            };
        }

        private static string NormalizeKey(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        }
    }
}
