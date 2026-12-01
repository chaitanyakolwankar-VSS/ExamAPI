using System;
using System.ComponentModel.DataAnnotations;

namespace ExamAPI.DTOs
{
    // --- Pattern DTOs ---
    public class PatternUpdateDto
    {
        [Required]
        public Guid PatternId { get; set; }
        [Required]
        public string PatternName { get; set; }
        public string Description { get; set; }
    }
    public class PatternCreateDto
    {
        public string PatternName { get; set; }
        public string Description { get; set; }
    }

    public class PatternDto
    {
        public Guid PatternId { get; set; }
        public string PatternName { get; set; }
        public string Description { get; set; }
    }

    // --- RuleSet DTOs ---
    public class RuleSetDto
    {
        public Guid RuleSetId { get; set; }
        public string Name { get; set; }
        public string? ExamType { get; set; }
        public bool IsActive { get; set; }
        public Guid PatternId { get; set; }
        public Guid? GradeMasterId { get; set; }
    }

    public class RuleSetCreateDto
    {
        [Required]
        public string Name { get; set; }
        public string? ExamType { get; set; }
        public bool IsActive { get; set; } = true;
        [Required]
        public Guid PatternId { get; set; }
        public Guid? GradeMasterId { get; set; }
    }

    public class RuleSetUpdateDto
    {
        [Required]
        public Guid RuleSetId { get; set; }
        [Required]
        public string Name { get; set; }
        public string? ExamType { get; set; }
        public bool IsActive { get; set; }
        public Guid? GradeMasterId { get; set; }
    }

    // --- GradeMaster DTOs ---
    public class GradeThresholdDto
    {
        public Guid? ThresholdId { get; set; }
        public string Grade { get; set; }
        public int GradePoint { get; set; }
        public decimal MinPercentage { get; set; }
        public decimal MaxPercentage { get; set; }
        public string PerformanceRemark { get; set; }
    }

    public class GradeMasterDto
    {
        public Guid GradeMasterId { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public List<GradeThresholdDto> Thresholds { get; set; }
    }

    public class GradeMasterCreateDto
    {
        [Required]
        public string Name { get; set; }
        public string Description { get; set; }
        public List<GradeThresholdDto> Thresholds { get; set; }
    }
    
    public class GradeMasterUpdateDto
    {
        [Required]
        public Guid GradeMasterId { get; set; }
        [Required]
        public string Name { get; set; }
        public string Description { get; set; }
        public List<GradeThresholdDto> Thresholds { get; set; }
    }

    // --- Rule DTOs ---
    public class RuleConditionDto
    {
        public Guid ConditionId { get; set; }
        public string FactName { get; set; }
        public string Operator { get; set; }
        public string Value { get; set; }
    }

    public class RuleConditionCreateDto
    {
        public Guid? ConditionId { get; set; }
        public string FactName { get; set; }
        public string Operator { get; set; }
        public string Value { get; set; }
    }

    public class RuleActionDto
    {
        public Guid ActionId { get; set; }
        public string? ActionType { get; set; }
        public string? CalculationMode { get; set; }
        public string? Param1Type { get; set; }
        public decimal? Param1Value { get; set; }
        public string? Param2Type { get; set; }
        public decimal? Param2Value { get; set; }
        public decimal? MaxLimit { get; set; }
        public string? Expression { get; set; }
        public int? MaxTargetCount { get; set; }
        public string? Target { get; set; }
        public bool AllOrNothing { get; set; }
        public string? GraceChart { get; set; }
    }

    public class RuleActionCreateDto
    {
        public Guid? ActionId { get; set; }
        public string? ActionType { get; set; }
        public string? CalculationMode { get; set; }
        public string? Param1Type { get; set; }
        public decimal? Param1Value { get; set; }
        public string? Param2Type { get; set; }
        public decimal? Param2Value { get; set; }
        public decimal? MaxLimit { get; set; }
        public string? Expression { get; set; }
        public int? MaxTargetCount { get; set; }
        public string? Target { get; set; }
        public bool AllOrNothing { get; set; }
        public string? GraceChart { get; set; }
    }

    public class RuleDto
    {
        public Guid RuleId { get; set; }
        public string Name { get; set; }
        public int Priority { get; set; }
        public bool IsEnabled { get; set; }
        public bool StopOnSuccess { get; set; }
        public string? OrdinanceSymbol { get; set; }
        public Guid RuleSetId { get; set; }
        public List<RuleConditionDto> Conditions { get; set; }
        public List<RuleActionDto> Actions { get; set; }
    }

    public class RuleCreateDto
    {
        [Required]
        public Guid RuleSetId { get; set; }
        [Required]
        public string Name { get; set; }
        public int Priority { get; set; }
        public bool IsEnabled { get; set; } = true;
        public bool StopOnSuccess { get; set; }
        public string? OrdinanceSymbol { get; set; }
        public List<RuleConditionCreateDto> Conditions { get; set; }
        public List<RuleActionCreateDto> Actions { get; set; }
    }

    public class RuleUpdateDto
    {
        [Required]
        public Guid RuleId { get; set; }
        [Required]
        public string Name { get; set; }
        public int Priority { get; set; }
        public bool IsEnabled { get; set; }
        public bool StopOnSuccess { get; set; }
        public string? OrdinanceSymbol { get; set; }
        public List<RuleConditionCreateDto> Conditions { get; set; }
        public List<RuleActionCreateDto> Actions { get; set; }
    }

    public class EngineMetadataDto
    {
        public List<string> Facts { get; set; } = new List<string>();
        public List<string> Actions { get; set; } = new List<string>();
        public List<string> Operators { get; set; } = new List<string> { "==", "!=", ">", ">=", "<", "<=" };

        /// <summary>Subject-scope tokens a rule action's Target may use (RuleAction.Target).</summary>
        public List<string> SubjectScopes { get; set; } = new List<string>();

        /// <summary>Configured head labels (SubjectCredits.HeadType), for the Target multiselect.</summary>
        public List<string> HeadTypes { get; set; } = new List<string>();

        /// <summary>Plain-language label/description/value kind for each entry of Facts.</summary>
        public List<FactDetailDto> FactDetails { get; set; } = new List<FactDetailDto>();

        /// <summary>Plain-language label/description for each entry of Actions.</summary>
        public List<ActionDetailDto> ActionDetails { get; set; } = new List<ActionDetailDto>();
    }

    public class FactDetailDto
    {
        public string Name { get; set; } = "";
        public string Label { get; set; } = "";
        public string Description { get; set; } = "";
        /// <summary>count | marks | percent | yesno | number</summary>
        public string ValueKind { get; set; } = "number";
    }

    public class ActionDetailDto
    {
        public string Name { get; set; } = "";
        public string Label { get; set; } = "";
        public string Description { get; set; } = "";
    }

    // --- "Test on a student" preview (nothing is saved) ---
    public class OrdinancePreviewRequestDto
    {
        public Guid ExamId { get; set; }
        public string? SeatNo { get; set; }
    }

    public class OrdinancePreviewDto
    {
        public string SeatNo { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string ExamName { get; set; } = "";
        public string RuleSetName { get; set; } = "";
        public string ResultBefore { get; set; } = "";
        public string ResultAfter { get; set; } = "";
        public decimal? SgpiAfter { get; set; }
        public List<PreviewSubjectDto> Subjects { get; set; } = new();
        public List<PreviewRuleDto> Rules { get; set; } = new();
    }

    public class PreviewSubjectDto
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>HeadWise | Combined</summary>
        public string PassingStrategy { get; set; } = "HeadWise";
        public bool PassedBefore { get; set; }
        public bool PassedAfter { get; set; }
        /// <summary>Subject-level grace of a combined subject, e.g. "2@"; null when none.</summary>
        public string? GraceSymbol { get; set; }
        public List<PreviewHeadDto> Heads { get; set; } = new();
    }

    public class PreviewHeadDto
    {
        public string Head { get; set; } = "";
        public string Label { get; set; } = "";
        public int OutOf { get; set; }
        public int Pass { get; set; }
        public int? MarksBefore { get; set; }
        public int? MarksAfter { get; set; }
        public bool Absent { get; set; }
        /// <summary>Symbol written on the head after the rules, e.g. "2@" (or "^" for resolution); null when none.</summary>
        public string? Grace { get; set; }
    }

    public class PreviewRuleDto
    {
        public Guid RuleId { get; set; }
        public string Name { get; set; } = "";
        public int Priority { get; set; }
        public string? Symbol { get; set; }
        public bool Enabled { get; set; }
        public bool Applied { get; set; }
        public List<PreviewConditionDto> Conditions { get; set; } = new();
        public string Effect { get; set; } = "";
    }

    public class PreviewConditionDto
    {
        public string Label { get; set; } = "";
        public string Operator { get; set; } = "";
        public string Value { get; set; } = "";
        public double Actual { get; set; }
        /// <summary>count | marks | percent | yesno | number, so the page can say "Yes"/"No".</summary>
        public string ValueKind { get; set; } = "number";
        public bool Met { get; set; }
    }
}
