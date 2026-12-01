using System.Collections.Generic;
using ExamAPI.Models;

namespace ExamAPI.Services.Result.Engine
{
    /// <summary>What one AddGrace action did (filled only when a trace is requested).</summary>
    public sealed class GraceTrace
    {
        public bool AllOrNothing { get; set; }
        /// <summary>"1@ to CSC601 ESE" per head/subject that received grace.</summary>
        public List<string> Given { get; } = new();
        /// <summary>Failing heads/subjects the action could not give grace to, and why (partial mode).</summary>
        public List<string> Skipped { get; } = new();
        /// <summary>Why nothing was given at all; null when something was.</summary>
        public string? Reason { get; set; }
    }

    public sealed class ConditionTrace
    {
        public string FactName { get; init; } = string.Empty;
        public string Operator { get; init; } = string.Empty;
        public string Value { get; init; } = string.Empty;
        public double Actual { get; init; }
        public bool Met { get; init; }
    }

    public sealed class RuleTraceEntry
    {
        public Rule Rule { get; init; } = null!;
        public List<ConditionTrace> Conditions { get; } = new();
        public bool ConditionsMet { get; set; }
        /// <summary>True when an earlier rule with "stop on success" ended the evaluation before this one.</summary>
        public bool SkippedByStop { get; set; }
        public string? StoppedBy { get; set; }
        public List<(RuleAction Action, GraceTrace? Grace)> Actions { get; } = new();
    }

    /// <summary>
    /// Optional recorder for the "test on a student" preview. Result processing takes it as a nullable
    /// parameter and records nothing when it is null, so normal runs are unchanged.
    /// </summary>
    public sealed class RuleTrace
    {
        public List<RuleTraceEntry> Entries { get; } = new();

        public RuleTraceEntry For(Rule rule)
        {
            foreach (var e in Entries) if (ReferenceEquals(e.Rule, rule)) return e;
            var entry = new RuleTraceEntry { Rule = rule };
            Entries.Add(entry);
            return entry;
        }
    }
}
