using ExamAPI.Services.Result.Engine;

namespace ExamAPI.Services.Common
{
    /// <summary>
    /// Exam-type comparison keys, tolerant of the ATKT spelling variants that exist in live
    /// data: Exam Master authors "A.T.K.T", historical/seeded data uses "KT" or "ATKT". All
    /// collapse to "ATKT". Minimal on purpose -- the proper fix (an ExamTypeMaster keyed by id)
    /// is deferred: see ATKT-15 in the ATKT/Revaluation task register.
    /// </summary>
    public static class ExamTypeKeys
    {
        public const string Atkt = "ATKT";
        /// <summary>Exam Master's "Re-Exam", normalised.</summary>
        public const string ReExam = "REEXAM";

        /// <summary>Uppercase alphanumerics; "KT" and "ATKT" (any punctuation) become "ATKT".</summary>
        public static string Canonical(string? examType)
        {
            var key = HeadTargetSpec.NormalizeKey(examType);
            return key is "KT" or "ATKT" ? Atkt : key;
        }

        /// <summary>True for "KT", "ATKT", "A.T.K.T" and any case/punctuation variant.</summary>
        public static bool IsAtkt(string? examType) => Canonical(examType) == Atkt;

        /// <summary>True for "Re-Exam", "REEXAM" and any case/punctuation variant.</summary>
        public static bool IsReExam(string? examType) => Canonical(examType) == ReExam;

        /// <summary>
        /// The kind printed after an exam's name on result sheets, as the old system did: "Regular", "A.T.K.T",
        /// "Re-Exam" or "Revaluation"; any other staff-entered type is printed as entered.
        /// </summary>
        public static string KindLabel(string? examType, bool isRevaluation)
        {
            if (isRevaluation) return "Revaluation";
            if (IsAtkt(examType)) return "A.T.K.T";
            if (IsReExam(examType)) return "Re-Exam";
            return string.IsNullOrWhiteSpace(examType) || Canonical(examType) == "REGULAR" ? "Regular" : examType.Trim();
        }

        /// <summary>"December 2026 (A.T.K.T)": the name with its kind, unless the name already says it.</summary>
        public static string NameWithKind(string? name, string? examType, bool isRevaluation)
        {
            var label = KindLabel(examType, isRevaluation);
            var text = string.IsNullOrWhiteSpace(name) ? "Exam" : name.Trim();
            return HeadTargetSpec.NormalizeKey(text).Contains(HeadTargetSpec.NormalizeKey(label)) ? text : $"{text} ({label})";
        }
    }
}
