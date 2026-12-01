using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ExamAPI.Models;

namespace ExamAPI.Services.Result.Engine.FactProviders
{
    /// <summary>
    /// Shared reading of "failing units" and "grace given" for the fact providers. A failing unit
    /// is a failing head of a head-wise subject, or a combined subject as a whole. Everything is
    /// read from the marks as they are now, so rules that run after an earlier grace see its effect.
    /// </summary>
    internal static class FailingUnits
    {
        private const string ResolutionSymbol = "^";
        public const string QuotaSymbol = "#";

        /// <summary>Marks each still-failing unit needs to pass (always greater than 0).</summary>
        public static IEnumerable<int> MarksNeeded(MarksMaster marksMaster)
        {
            if (marksMaster.StudentMarks == null) yield break;

            foreach (var group in marksMaster.StudentMarks.GroupBy(sm => sm.SubjectId))
            {
                var verdict = SubjectPassEvaluator.Evaluate(group);

                if (verdict.IsCombined)
                {
                    var given = marksMaster.SubjectResults?
                        .Where(r => r.SubjectId == group.Key).Sum(r => r.GraceApplied) ?? 0;
                    var needed = verdict.Deficit - given;
                    if (needed > 0) yield return needed;
                    continue;
                }

                foreach (var sm in group)
                {
                    var needed = SubjectPassEvaluator.GetHeadPass(sm) - (sm.Marks ?? 0);
                    if (needed > 0) yield return needed;
                }
            }
        }

        /// <summary>Heads / combined subjects carrying grace; quotaOnly limits to the "#" symbol.</summary>
        public static int GraceCount(MarksMaster marksMaster, bool quotaOnly)
        {
            var count = 0;

            if (marksMaster.StudentMarks != null)
            {
                foreach (var group in marksMaster.StudentMarks.GroupBy(sm => sm.SubjectId))
                {
                    if (SubjectPassEvaluator.Evaluate(group).IsCombined) continue;
                    count += group.Count(sm => quotaOnly ? HasQuota(sm.Grace) : HasOrdinanceGrace(sm.Grace));
                }

                var combinedIds = marksMaster.StudentMarks.GroupBy(sm => sm.SubjectId)
                    .Where(g => SubjectPassEvaluator.Evaluate(g).IsCombined)
                    .Select(g => g.Key).ToHashSet();

                count += marksMaster.SubjectResults?.Count(r =>
                    combinedIds.Contains(r.SubjectId) && r.GraceApplied > 0 &&
                    (!quotaOnly || HasQuota(r.GraceSymbol))) ?? 0;
            }

            return count;
        }

        private static bool HasQuota(string? text) => text?.Contains(QuotaSymbol) ?? false;

        /// <summary>Resolution is "n^"; anything else non-empty (e.g. "2$", "3#", "2") is ordinance grace.</summary>
        private static bool HasOrdinanceGrace(string? grace)
        {
            if (string.IsNullOrWhiteSpace(grace)) return false;
            if (!grace.Contains(ResolutionSymbol)) return true;
            return grace.Any(c => c != '^' && !char.IsDigit(c) && !char.IsWhiteSpace(c));
        }
    }

    public class MarksNeededLargestProvider : IFactProvider
    {
        public string FactName => "MarksNeededLargest";

        public Task<double> GetValueAsync(StudentMaster? student, MarksMaster marksMaster) =>
            Task.FromResult((double)FailingUnits.MarksNeeded(marksMaster).DefaultIfEmpty(0).Max());
    }

    public class MarksNeededTotalProvider : IFactProvider
    {
        public string FactName => "MarksNeededTotal";

        public Task<double> GetValueAsync(StudentMaster? student, MarksMaster marksMaster) =>
            Task.FromResult((double)FailingUnits.MarksNeeded(marksMaster).Sum());
    }

    public class IsEvenSemesterProvider : IFactProvider
    {
        public string FactName => "IsEvenSemester";

        public Task<double> GetValueAsync(StudentMaster? student, MarksMaster marksMaster)
        {
            var ok = double.TryParse(marksMaster.SemesterId?.Replace("Sem-", ""), out var s);
            return Task.FromResult(ok && s > 0 && s % 2 == 0 ? 1.0 : 0.0);
        }
    }

    public class GraceGivenCountProvider : IFactProvider
    {
        public string FactName => "GraceGivenCount";

        public Task<double> GetValueAsync(StudentMaster? student, MarksMaster marksMaster) =>
            Task.FromResult((double)FailingUnits.GraceCount(marksMaster, quotaOnly: false));
    }

    public class QuotaGraceGivenCountProvider : IFactProvider
    {
        public string FactName => "QuotaGraceGivenCount";

        public Task<double> GetValueAsync(StudentMaster? student, MarksMaster marksMaster) =>
            Task.FromResult((double)FailingUnits.GraceCount(marksMaster, quotaOnly: true));
    }
}
