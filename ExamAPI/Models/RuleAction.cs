using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ExamAPI.Models
{
    public class RuleAction : BaseEntity
    {
        [Key]
        public Guid ActionId { get; set; }

        [MaxLength(50)]
        public string? ActionType { get; set; }

        [MaxLength(50)]
        public string? CalculationMode { get; set; }

        [MaxLength(50)]
        public string? Param1Type { get; set; }

        [Column(TypeName = "decimal(18,2)")] // SQL Decimal precision
        public decimal? Param1Value { get; set; }

        [MaxLength(50)]
        public string? Param2Type { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Param2Value { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? MaxLimit { get; set; }

        [MaxLength(255)]
        public string? Expression { get; set; }

        public int? MaxTargetCount { get; set; }

        /// <summary>
        /// Grace: give it only when every failing head/subject in scope then passes; otherwise change nothing
        /// (no marks, no symbol). Absent or resolved work in scope can never pass, so it blocks the whole award.
        /// </summary>
        public bool AllOrNothing { get; set; }

        /// <summary>
        /// Grace: the per head/subject limit by that unit's out-of marks, as JSON rows
        /// [{"upTo":50,"marks":2},{"upTo":100,"marks":3},...,{"upTo":null,"marks":10}] (upTo null = anything above).
        /// When set it is the per-unit limit, like the old getGraceFor42 chart.
        /// </summary>
        [MaxLength(1000)]
        public string? GraceChart { get; set; }

        [MaxLength(100)]
        public string? Target { get; set; }

        // Foreign Key
        public Guid? RuleId { get; set; }
        [ForeignKey(nameof(RuleId))]
        public Rule? Rule { get; set; }
    }
}