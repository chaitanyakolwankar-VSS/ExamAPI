using ExamAPI.Data;
using ExamAPI.DTOs;
using ExamAPI.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ExamAPI.Services.Result.Engine;

namespace ExamAPI.Services.Ordinance
{
    public class OrdinanceService : IOrdinanceService
    {
        private readonly ApplicationDbContext _context;
        private readonly EngineRegistry _engineRegistry;

        public OrdinanceService(ApplicationDbContext context, EngineRegistry engineRegistry)
        {
            _context = context;
            _engineRegistry = engineRegistry;
        }

        // Platform-wide template rows (CollegeId == null) are visible to every college through the query filter,
        // so a college user must not change them: that would change them for every college. Rows of the caller's
        // own college (the only other rows the filter lets through) are always theirs to change.
        private const string TemplateRefusal = "This is a shared template and can only be changed by the platform administrator.";

        private void EnsureCanChange(Guid? rowCollegeId)
        {
            if (rowCollegeId == null && !_context.CurrentIsPlatformAdmin)
                throw new InvalidOperationException(TemplateRefusal);
        }

        /// <summary>
        /// A rule set the caller may attach rules to or change rules of: loaded through the tenant-filtered RuleSets
        /// (Rule itself is not filtered), so another college's rule set is "not found". Null when not visible.
        /// </summary>
        /// <summary>
        /// A rule set may only point at a pattern and a grading scale the caller can see (their college's, or a shared
        /// template grading scale); the ids come from the request, so another college's would otherwise be accepted.
        /// </summary>
        private async Task EnsureRuleSetLinksVisibleAsync(Guid? patternId, Guid? gradeMasterId)
        {
            if (patternId != null && !await _context.PatternMasters.AnyAsync(p => p.PatternId == patternId))
                throw new InvalidOperationException("Pattern not found.");
            if (gradeMasterId != null && !await _context.GradeMasters.AnyAsync(g => g.GradeMasterId == gradeMasterId && !g.IsDeleted))
                throw new InvalidOperationException("Grade master not found.");
        }

        private async Task<RuleSet?> FindRuleSetForWriteAsync(Guid? ruleSetId)
        {
            if (ruleSetId == null) return null;
            var ruleSet = await _context.RuleSets.FirstOrDefaultAsync(rs => rs.RuleSetId == ruleSetId && !rs.IsDeleted);
            if (ruleSet == null) return null;
            EnsureCanChange(ruleSet.CollegeId);
            return ruleSet;
        }

        // === Pattern Methods ===
        public async Task<IEnumerable<PatternDto>> GetPatternsAsync()
        {
            return await _context.PatternMasters
                .Where(p => !p.IsDeleted)
                .Select(p => new PatternDto
                {
                    PatternId = p.PatternId,
                    PatternName = p.PatternName,
                    Description = p.Description
                })
                .ToListAsync();
        }

        public async Task<PatternDto> GetPatternByIdAsync(Guid patternId)
        {
            var pattern = await _context.PatternMasters
                .Where(p => p.PatternId == patternId && !p.IsDeleted)
                .Select(p => new PatternDto
                {
                    PatternId = p.PatternId,
                    PatternName = p.PatternName,
                    Description = p.Description
                })
                .FirstOrDefaultAsync();

            return pattern;
        }

        public async Task<PatternDto> CreatePatternAsync(PatternCreateDto patternDto, Guid collegeId)
        {
            var pattern = new PatternMaster
            {
                PatternId = Guid.NewGuid(),
                PatternName = patternDto.PatternName,
                Description = patternDto.Description,
                CollegeId = collegeId,
                CreatedAt = DateTime.UtcNow,
            };

            _context.PatternMasters.Add(pattern);
            await _context.SaveChangesAsync();

            return new PatternDto
            {
                PatternId = pattern.PatternId,
                PatternName = pattern.PatternName,
                Description = pattern.Description
            };
        }

        public async Task<bool> UpdatePatternAsync(PatternUpdateDto patternDto)
        {
            var existingPattern = await _context.PatternMasters
                .FirstOrDefaultAsync(p => p.PatternId == patternDto.PatternId);

            if (existingPattern == null || existingPattern.IsDeleted) return false;

            var oldName = existingPattern.PatternName;
            var newName = patternDto.PatternName?.Trim() ?? "";
            if (newName == "") throw new InvalidOperationException("Enter the pattern name.");
            if (!string.Equals(oldName, newName, StringComparison.Ordinal)
                && await _context.PatternMasters.AnyAsync(p => p.PatternId != existingPattern.PatternId && p.PatternName == newName))
                throw new InvalidOperationException($"A pattern named \"{newName}\" already exists.");

            existingPattern.PatternName = newName;
            existingPattern.Description = patternDto.Description;
            existingPattern.UpdatedAt = DateTime.UtcNow;
            _context.PatternMasters.Update(existingPattern);

            // Subjects, enrolments, marks and declared results store the pattern by name, so a rename has to
            // follow it everywhere (this college only, via the tenant filter) or they all drop out of every list.
            if (!string.Equals(oldName, newName, StringComparison.Ordinal))
            {
                foreach (var s in await _context.SubjectMasters.Where(x => x.Pattern == oldName).ToListAsync()) s.Pattern = newName;
                foreach (var e in await _context.StudentEligibilities.Where(x => x.Pattern == oldName).ToListAsync()) e.Pattern = newName;
                foreach (var m in await _context.MarksMasters.Where(x => x.Pattern == oldName).ToListAsync()) m.Pattern = newName;
                foreach (var d in await _context.DeclareResults.Where(x => x.Pattern == oldName).ToListAsync()) d.Pattern = newName;
            }

            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeletePatternAsync(Guid patternId)
        {
            var existingPattern = await _context.PatternMasters
                .FirstOrDefaultAsync(p => p.PatternId == patternId);

            if (existingPattern == null || existingPattern.IsDeleted) return false;

            existingPattern.IsDeleted = true;
            existingPattern.DeletedAt = DateTime.UtcNow;

            _context.PatternMasters.Update(existingPattern);
            await _context.SaveChangesAsync();
            return true;
        }

        // === Grade Master Methods ===
        public async Task<IEnumerable<GradeMasterDto>> GetGradeMastersAsync()
        {
            var grades = await _context.GradeMasters
                .Include(g => g.Thresholds)
                .Where(g => !g.IsDeleted)
                .ToListAsync();

            return grades.Select(g => new GradeMasterDto
            {
                GradeMasterId = g.GradeMasterId,
                Name = g.Name,
                Description = g.Description,
                Thresholds = g.Thresholds?.Where(t => !t.IsDeleted).Select(t => new GradeThresholdDto
                {
                    ThresholdId = t.ThresholdId,
                    Grade = t.Grade,
                    GradePoint = t.GradePoint,
                    MinPercentage = t.MinPercentage,
                    MaxPercentage = t.MaxPercentage,
                    PerformanceRemark = t.PerformanceRemark
                }).OrderByDescending(t => t.MinPercentage).ToList() ?? new List<GradeThresholdDto>()
            });
        }

        public async Task<GradeMasterDto> CreateGradeMasterAsync(GradeMasterCreateDto gradeDto)
        {
            var gradeMaster = new GradeMaster
            {
                GradeMasterId = Guid.NewGuid(),
                Name = gradeDto.Name,
                Description = gradeDto.Description,
                CreatedAt = DateTime.UtcNow,
                Thresholds = gradeDto.Thresholds?.Select(t => new GradeThreshold
                {
                    ThresholdId = Guid.NewGuid(),
                    Grade = t.Grade,
                    GradePoint = t.GradePoint,
                    MinPercentage = t.MinPercentage,
                    MaxPercentage = t.MaxPercentage,
                    PerformanceRemark = t.PerformanceRemark,
                    CreatedAt = DateTime.UtcNow
                }).ToList()
            };

            _context.GradeMasters.Add(gradeMaster);
            await _context.SaveChangesAsync();

            return new GradeMasterDto
            {
                GradeMasterId = gradeMaster.GradeMasterId,
                Name = gradeMaster.Name,
                Description = gradeMaster.Description,
                Thresholds = gradeMaster.Thresholds?.Select(t => new GradeThresholdDto
                {
                    ThresholdId = t.ThresholdId,
                    Grade = t.Grade,
                    GradePoint = t.GradePoint,
                    MinPercentage = t.MinPercentage,
                    MaxPercentage = t.MaxPercentage,
                    PerformanceRemark = t.PerformanceRemark
                }).OrderByDescending(t => t.MinPercentage).ToList() ?? new List<GradeThresholdDto>()
            };
        }

        public async Task<bool> UpdateGradeMasterAsync(GradeMasterUpdateDto gradeDto)
        {
            var existingGradeMaster = await _context.GradeMasters
                .Include(g => g.Thresholds.Where(t => !t.IsDeleted))
                .FirstOrDefaultAsync(g => g.GradeMasterId == gradeDto.GradeMasterId);

            if (existingGradeMaster == null || existingGradeMaster.IsDeleted) return false;
            EnsureCanChange(existingGradeMaster.CollegeId); // shared template grading scale: platform admin only

            existingGradeMaster.Name = gradeDto.Name;
            existingGradeMaster.Description = gradeDto.Description;
            existingGradeMaster.UpdatedAt = DateTime.UtcNow;

            var existingThresholds = existingGradeMaster.Thresholds.ToList();
            var incomingThresholds = gradeDto.Thresholds ?? new List<GradeThresholdDto>();
            var processedThresholdIds = new HashSet<Guid>();

            foreach (var tDto in incomingThresholds)
            {
                if (tDto.ThresholdId.HasValue)
                {
                    var existingThreshold = existingThresholds.FirstOrDefault(t => t.ThresholdId == tDto.ThresholdId.Value);
                    if (existingThreshold != null)
                    {
                        existingThreshold.Grade = tDto.Grade;
                        existingThreshold.GradePoint = tDto.GradePoint;
                        existingThreshold.MinPercentage = tDto.MinPercentage;
                        existingThreshold.MaxPercentage = tDto.MaxPercentage;
                        existingThreshold.PerformanceRemark = tDto.PerformanceRemark;
                        existingThreshold.UpdatedAt = DateTime.UtcNow;

                        processedThresholdIds.Add(existingThreshold.ThresholdId);
                        _context.Entry(existingThreshold).State = EntityState.Modified;
                        continue;
                    }
                }

                var newThreshold = new GradeThreshold
                {
                    ThresholdId = Guid.NewGuid(),
                    Grade = tDto.Grade,
                    GradePoint = tDto.GradePoint,
                    MinPercentage = tDto.MinPercentage,
                    MaxPercentage = tDto.MaxPercentage,
                    PerformanceRemark = tDto.PerformanceRemark,
                    CreatedAt = DateTime.UtcNow,
                    GradeMasterId = existingGradeMaster.GradeMasterId
                };
                _context.GradeThresholds.Add(newThreshold);
            }

            foreach (var threshold in existingThresholds)
            {
                if (!processedThresholdIds.Contains(threshold.ThresholdId))
                {
                    threshold.IsDeleted = true;
                    threshold.DeletedAt = DateTime.UtcNow;
                    _context.Entry(threshold).State = EntityState.Modified;
                }
            }

            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteGradeMasterAsync(Guid gradeMasterId)
        {
            var existingGradeMaster = await _context.GradeMasters
                .Include(g => g.Thresholds)
                .FirstOrDefaultAsync(g => g.GradeMasterId == gradeMasterId);

            if (existingGradeMaster == null || existingGradeMaster.IsDeleted) return false;
            EnsureCanChange(existingGradeMaster.CollegeId); // shared template grading scale: platform admin only

            existingGradeMaster.IsDeleted = true;
            existingGradeMaster.DeletedAt = DateTime.UtcNow;

            if (existingGradeMaster.Thresholds != null)
            {
                foreach (var threshold in existingGradeMaster.Thresholds)
                {
                    if (!threshold.IsDeleted)
                    {
                        threshold.IsDeleted = true;
                        threshold.DeletedAt = DateTime.UtcNow;
                        _context.Entry(threshold).State = EntityState.Modified;
                    }
                }
            }

            _context.GradeMasters.Update(existingGradeMaster);
            await _context.SaveChangesAsync();
            return true;
        }

        // === RuleSet Methods ===
        public async Task<IEnumerable<RuleSetDto>> GetRuleSetsByPatternAsync(Guid patternId)
        {
            return await _context.RuleSets
                .Where(rs => rs.PatternId == patternId && !rs.IsDeleted)
                .Select(rs => new RuleSetDto
                {
                    RuleSetId = rs.RuleSetId,
                    Name = rs.Name,
                    ExamType = rs.ExamType,
                    IsActive = rs.IsActive,
                    PatternId = rs.PatternId,
                    GradeMasterId = rs.GradeMasterId
                })
                .ToListAsync();
        }

        public async Task<RuleSetDto> CreateRuleSetAsync(RuleSetCreateDto ruleSetDto)
        {
            await EnsureRuleSetLinksVisibleAsync(ruleSetDto.PatternId, ruleSetDto.GradeMasterId);
            var ruleSet = new RuleSet
            {
                RuleSetId = Guid.NewGuid(),
                Name = ruleSetDto.Name,
                ExamType = ruleSetDto.ExamType,
                IsActive = ruleSetDto.IsActive,
                PatternId = ruleSetDto.PatternId,
                GradeMasterId = ruleSetDto.GradeMasterId,
                CreatedAt = DateTime.UtcNow
            };

            _context.RuleSets.Add(ruleSet);
            await _context.SaveChangesAsync();

            return new RuleSetDto
            {
                RuleSetId = ruleSet.RuleSetId,
                Name = ruleSet.Name,
                ExamType = ruleSet.ExamType,
                IsActive = ruleSet.IsActive,
                PatternId = ruleSet.PatternId,
                GradeMasterId = ruleSet.GradeMasterId
            };
        }

        public async Task<bool> UpdateRuleSetAsync(RuleSetUpdateDto ruleSetDto)
        {
            var existingRuleSet = await _context.RuleSets
                .FirstOrDefaultAsync(rs => rs.RuleSetId == ruleSetDto.RuleSetId);

            if (existingRuleSet == null || existingRuleSet.IsDeleted) return false;
            EnsureCanChange(existingRuleSet.CollegeId); // shared template rule set: platform admin only
            await EnsureRuleSetLinksVisibleAsync(null, ruleSetDto.GradeMasterId);

            existingRuleSet.Name = ruleSetDto.Name;
            existingRuleSet.ExamType = ruleSetDto.ExamType;
            existingRuleSet.IsActive = ruleSetDto.IsActive;
            existingRuleSet.GradeMasterId = ruleSetDto.GradeMasterId;
            existingRuleSet.UpdatedAt = DateTime.UtcNow;

            _context.RuleSets.Update(existingRuleSet);
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteRuleSetAsync(Guid ruleSetId)
        {
            var existingRuleSet = await _context.RuleSets
                .FirstOrDefaultAsync(rs => rs.RuleSetId == ruleSetId);

            if (existingRuleSet == null || existingRuleSet.IsDeleted) return false;
            EnsureCanChange(existingRuleSet.CollegeId); // shared template rule set: platform admin only

            existingRuleSet.IsDeleted = true;
            existingRuleSet.DeletedAt = DateTime.UtcNow;

            _context.RuleSets.Update(existingRuleSet);
            await _context.SaveChangesAsync();
            return true;
        }

        // === Rule Methods ===
        public async Task<IEnumerable<RuleDto>> GetRulesByRuleSetAsync(Guid ruleSetId)
        {
            // Rule is not tenant-filtered: only list rules of a rule set this caller can see (own college or a shared
            // template), so another college's rules are never returned.
            var visible = await _context.RuleSets.AnyAsync(rs => rs.RuleSetId == ruleSetId && !rs.IsDeleted);
            if (!visible) return new List<RuleDto>();

            var rules = await _context.Rules
                .Include(r => r.Conditions)
                .Include(r => r.Actions)
                .Where(r => r.RuleSetId == ruleSetId && !r.IsDeleted)
                .ToListAsync();

            return rules.Select(r => new RuleDto
            {
                RuleId = r.RuleId,
                Name = r.Name,
                Priority = r.Priority,
                IsEnabled = r.IsEnabled,
                StopOnSuccess = r.StopOnSuccess,
                OrdinanceSymbol = r.OrdinanceSymbol,
                RuleSetId = r.RuleSetId ?? Guid.Empty,
                Conditions = r.Conditions?.Where(c => !c.IsDeleted).Select(c => new RuleConditionDto
                {
                    ConditionId = c.ConditionId,
                    FactName = c.FactName,
                    Operator = c.Operator,
                    Value = c.Value
                }).ToList() ?? new List<RuleConditionDto>(),
                Actions = r.Actions?.Where(a => !a.IsDeleted).Select(a => new RuleActionDto
                {
                    ActionId = a.ActionId,
                    ActionType = a.ActionType,
                    CalculationMode = a.CalculationMode,
                    Param1Type = a.Param1Type,
                    Param1Value = a.Param1Value,
                    Param2Type = a.Param2Type,
                    Param2Value = a.Param2Value,
                    MaxLimit = a.MaxLimit,
                    Expression = a.Expression,
                    MaxTargetCount = a.MaxTargetCount,
                    AllOrNothing = a.AllOrNothing,
                    GraceChart = a.GraceChart,
                    Target = a.Target
                }).ToList() ?? new List<RuleActionDto>()
            });
        }

        /// <summary>
        /// Save-time check for rule actions, so a rule that could never do anything is refused
        /// with a message instead of silently no-oping at result time.
        /// <para>
        /// An AddGrace rule spends a grace pool of <c>MaxLimit ?? Param1Value</c> (see
        /// AddGraceHandler). A grace-chart rule keeps its per-subject amount in the Expression and
        /// Param1Value 0, so without a positive MaxLimit its pool is 0 and it never grants anything.
        /// </para>
        /// </summary>
        /// <exception cref="InvalidOperationException">An action is not usable as configured.</exception>
        public static void ValidateActions(IEnumerable<RuleActionCreateDto>? actions)
        {
            if (actions == null) return;

            var n = 0;
            foreach (var action in actions)
            {
                n++;
                var type = action.ActionType?.Trim();
                var isAddGrace = string.Equals(type, "AddGrace", StringComparison.OrdinalIgnoreCase);

                if (isAddGrace)
                {
                    var pool = action.MaxLimit ?? action.Param1Value ?? 0;
                    if (pool <= 0)
                    {
                        throw new InvalidOperationException(
                            "An AddGrace action needs a positive Max Limit (the total grace marks a student can receive under this rule). " +
                            "Without it the grace pool is 0 and the rule would never grant grace.");
                    }
                }
                else if (action.AllOrNothing)
                {
                    throw new InvalidOperationException(
                        $"Action {n}: 'All or nothing' only applies to 'Give grace marks'. Untick it for '{GetActionDetail(type ?? "").Label}'.");
                }

                if (action.MaxTargetCount.HasValue && action.MaxTargetCount.Value < 0)
                    throw new InvalidOperationException(
                        $"Action {n}: 'At most how many heads/subjects' cannot be negative. Enter 0 or more, or leave it blank for no limit.");

                if (!string.IsNullOrWhiteSpace(action.GraceChart))
                    ValidateGraceChart(action.GraceChart!, n);

                if (!string.IsNullOrWhiteSpace(action.Expression))
                {
                    bool bad;
                    try { bad = new NCalc.Expression(action.Expression).HasErrors(); }
                    catch { bad = true; }
                    if (bad)
                        throw new InvalidOperationException(
                            $"Action {n}: the formula '{action.Expression}' is not valid. Check brackets and operators, e.g. SubjectOutOf * 0.05.");
                }
            }
        }

        private static void ValidateGraceChart(string json, int n)
        {
            List<GraceChartRow>? rows;
            try
            {
                rows = System.Text.Json.JsonSerializer.Deserialize<List<GraceChartRow>>(json,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (System.Text.Json.JsonException)
            {
                throw new InvalidOperationException(
                    $"Action {n}: the grace chart is not valid. Use rows like [{{\"upTo\":50,\"marks\":2}},{{\"upTo\":null,\"marks\":10}}].");
            }
            if (rows == null || rows.Count == 0)
                throw new InvalidOperationException($"Action {n}: the grace chart needs at least one row.");

            decimal? prev = null;
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.Marks < 0)
                    throw new InvalidOperationException($"Action {n}: grace chart row {i + 1} has negative marks. Enter 0 or more.");
                if (row.UpTo == null)
                {
                    if (i != rows.Count - 1)
                        throw new InvalidOperationException(
                            $"Action {n}: only the last grace chart row may have a blank 'up to' (meaning anything above). Move it to the end.");
                    continue;
                }
                if (prev.HasValue && row.UpTo.Value <= prev.Value)
                    throw new InvalidOperationException(
                        $"Action {n}: grace chart 'up to' values must keep increasing (row {i + 1} is {row.UpTo} after {prev}).");
                prev = row.UpTo;
            }
        }

        private sealed class GraceChartRow
        {
            public decimal? UpTo { get; set; }
            public decimal Marks { get; set; }
        }

        /// <summary>
        /// Full save-time check of a rule's conditions and actions. Fact names are checked against
        /// the engine registry (skipped if it has no facts, e.g. a bare test registry).
        /// </summary>
        public void ValidateRule(IEnumerable<RuleConditionCreateDto>? conditions, IEnumerable<RuleActionCreateDto>? actions)
        {
            if (conditions != null)
            {
                var known = new HashSet<string>(_engineRegistry.GetRegisteredFacts(), StringComparer.OrdinalIgnoreCase);
                var ops = new[] { "==", "!=", ">", ">=", "<", "<=" };
                var n = 0;
                foreach (var c in conditions)
                {
                    n++;
                    var fact = c.FactName?.Trim() ?? "";
                    if (fact.Length == 0 || (known.Count > 0 && !known.Contains(fact)))
                        throw new InvalidOperationException(
                            $"Condition {n}: '{fact}' is not a known fact. Pick one from the list.");
                    var detail = GetFactDetail(fact);
                    if (!ops.Contains(c.Operator?.Trim()))
                        throw new InvalidOperationException(
                            $"Condition {n}: '{c.Operator}' is not a valid comparison. Use one of ==, !=, >, >=, <, <=.");

                    var value = c.Value?.Trim() ?? "";
                    if (detail.ValueKind == "yesno")
                    {
                        if (value != "1" && value != "0")
                            throw new InvalidOperationException(
                                $"Condition {n}: '{detail.Label}' is a yes/no check. Enter 1 for yes or 0 for no.");
                    }
                    else if (!decimal.TryParse(value, System.Globalization.NumberStyles.Float,
                                 System.Globalization.CultureInfo.InvariantCulture, out _))
                    {
                        throw new InvalidOperationException(
                            $"Condition {n}: '{detail.Label}' needs a number, e.g. 3.");
                    }
                }
            }
            ValidateActions(actions);
        }

        private static readonly Dictionary<string, FactDetailDto> FactDetailMap = BuildFactDetails();

        private static Dictionary<string, FactDetailDto> BuildFactDetails()
        {
            var d = new Dictionary<string, FactDetailDto>(StringComparer.OrdinalIgnoreCase);
            void Add(string name, string label, string kind, string desc) =>
                d[name] = new FactDetailDto { Name = name, Label = label, ValueKind = kind, Description = desc };

            Add("FailedHeadCount", "Failing heads/subjects", "count",
                "Heads that failed in head-wise subjects, plus whole subjects that failed where the subject passes on its total.");
            Add("FailedSubjectCount", "Failing subjects", "count", "Number of subjects the student failed.");
            Add("MarksNeededLargest", "Most marks needed in any one failing head/subject", "marks",
                "The largest shortfall to the passing mark among the failing heads/subjects.");
            Add("MarksNeededTotal", "Total marks needed to pass everything", "marks",
                "The sum of marks short of passing across all failing heads/subjects.");
            Add("IsAbsent", "Absent in any head", "yesno", "Whether the student was absent in any head or subject.");
            Add("IsCarryForward", "Has carried-forward marks", "yesno", "Whether any marks are carried forward from an earlier attempt.");
            Add("TotalMarks", "Total marks obtained", "marks", "The student's total marks for the semester.");
            Add("Percentage", "Percentage", "percent", "The student's percentage for the semester.");
            Add("SemesterNo", "Semester number", "number", "The semester being processed, e.g. 3.");
            Add("IsEvenSemester", "Even semester", "yesno", "Whether the semester number is even.");
            Add("YearlyPercentageCreditsEarned", "Credits earned this year (%)", "percent",
                "Percentage of the year's credits the student has earned.");
            Add("IsATKT", "ATKT / Re-exam attempt", "yesno", "Whether this is an ATKT or re-exam attempt.");
            Add("HasQuota", "Has any quota (NSS/NCC/Sports/DLLE/EXT/LD)", "yesno", "Whether the student belongs to any quota category.");
            Add("IsSports", "Sports quota", "yesno", "Whether the student has the sports quota.");
            Add("IsNCC", "NCC", "yesno", "Whether the student is in NCC.");
            Add("IsNSS", "NSS", "yesno", "Whether the student is in NSS.");
            Add("IsDLLE", "DLLE", "yesno", "Whether the student is in DLLE.");
            Add("IsEXT", "EXT quota", "yesno", "Whether the student has the EXT quota.");
            Add("IsDyslexic", "Learning disability (LD)", "yesno", "Whether the student has a learning disability.");
            Add("GraceGivenCount", "Heads/subjects already given grace", "count",
                "How many heads/subjects have already received grace from earlier rules.");
            Add("QuotaGraceGivenCount", "Heads/subjects given O.229 (#) grace", "count",
                "How many heads/subjects have already received O.229 (#) quota grace.");
            return d;
        }

        public static FactDetailDto GetFactDetail(string name)
        {
            if (FactDetailMap.TryGetValue(name ?? "", out var found)) return found;
            return new FactDetailDto { Name = name ?? "", Label = name ?? "", ValueKind = "number", Description = "" };
        }

        private static readonly Dictionary<string, ActionDetailDto> ActionDetailMap = new(StringComparer.OrdinalIgnoreCase)
        {
            ["AddGrace"] = new() { Name = "AddGrace", Label = "Give grace marks", Description = "Adds grace marks to failing heads/subjects so they can pass, within the limit you set." },
            ["UpgradeGrade"] = new() { Name = "UpgradeGrade", Label = "Raise to the next grade", Description = "Moves the subject up to the next grade." },
            ["AddBonusSGPI"] = new() { Name = "AddBonusSGPI", Label = "Add to SGPI", Description = "Adds a bonus amount to the student's SGPI." },
            ["DowngradeGP"] = new() { Name = "DowngradeGP", Label = "Lower the grade point", Description = "Reduces the grade point of the subject." },
            ["SetResult"] = new() { Name = "SetResult", Label = "Set the result", Description = "Sets the student's final result, e.g. Pass or Fail." },
            ["SetResultRemark"] = new() { Name = "SetResultRemark", Label = "Set the result remark", Description = "Writes a remark against the result." },
            ["AllowExamAssignment"] = new() { Name = "AllowExamAssignment", Label = "Allow exam assignment", Description = "Lets the student be assigned to the ATKT / re-exam." },
        };

        public static ActionDetailDto GetActionDetail(string name)
        {
            if (ActionDetailMap.TryGetValue(name ?? "", out var found)) return found;
            return new ActionDetailDto { Name = name ?? "", Label = name ?? "", Description = "" };
        }

        public async Task<RuleDto> CreateRuleAsync(RuleCreateDto ruleDto)
        {
            ValidateRule(ruleDto.Conditions, ruleDto.Actions);

            // Rule is not tenant-filtered, so check the rule set itself: it must be the caller's college's (or the
            // caller is the platform admin, for a shared template), otherwise rules could be planted in another college.
            if (await FindRuleSetForWriteAsync(ruleDto.RuleSetId) == null)
                throw new InvalidOperationException("RuleSet not found.");

            var rule = new Rule
            {
                RuleId = Guid.NewGuid(),
                Name = ruleDto.Name,
                Priority = ruleDto.Priority,
                IsEnabled = ruleDto.IsEnabled,
                StopOnSuccess = ruleDto.StopOnSuccess,
                OrdinanceSymbol = ruleDto.OrdinanceSymbol,
                RuleSetId = ruleDto.RuleSetId,
                CreatedAt = DateTime.UtcNow,
                Conditions = ruleDto.Conditions?.Select(c => new RuleCondition
                {
                    ConditionId = Guid.NewGuid(),
                    FactName = c.FactName,
                    Operator = c.Operator,
                    Value = c.Value,
                    CreatedAt = DateTime.UtcNow
                }).ToList(),
                Actions = ruleDto.Actions?.Select(a => new RuleAction
                {
                    ActionId = Guid.NewGuid(),
                    ActionType = a.ActionType,
                    CalculationMode = a.CalculationMode,
                    Param1Type = a.Param1Type,
                    Param1Value = a.Param1Value,
                    Param2Type = a.Param2Type,
                    Param2Value = a.Param2Value,
                    MaxLimit = a.MaxLimit,
                    Expression = a.Expression,
                    MaxTargetCount = a.MaxTargetCount,
                    AllOrNothing = a.AllOrNothing,
                    GraceChart = a.GraceChart,
                    Target = a.Target,
                    CreatedAt = DateTime.UtcNow
                }).ToList()
            };

            _context.Rules.Add(rule);
            await _context.SaveChangesAsync();

            return new RuleDto
            {
                RuleId = rule.RuleId,
                Name = rule.Name,
                Priority = rule.Priority,
                IsEnabled = rule.IsEnabled,
                StopOnSuccess = rule.StopOnSuccess,
                OrdinanceSymbol = rule.OrdinanceSymbol,
                RuleSetId = rule.RuleSetId ?? Guid.Empty,
                Conditions = rule.Conditions?.Select(c => new RuleConditionDto
                {
                    ConditionId = c.ConditionId,
                    FactName = c.FactName,
                    Operator = c.Operator,
                    Value = c.Value
                }).ToList() ?? new List<RuleConditionDto>(),
                Actions = rule.Actions?.Select(a => new RuleActionDto
                {
                    ActionId = a.ActionId,
                    ActionType = a.ActionType,
                    CalculationMode = a.CalculationMode,
                    Param1Type = a.Param1Type,
                    Param1Value = a.Param1Value,
                    Param2Type = a.Param2Type,
                    Param2Value = a.Param2Value,
                    MaxLimit = a.MaxLimit,
                    Expression = a.Expression,
                    MaxTargetCount = a.MaxTargetCount,
                    AllOrNothing = a.AllOrNothing,
                    GraceChart = a.GraceChart,
                    Target = a.Target
                }).ToList() ?? new List<RuleActionDto>()
            };
        }

        public async Task<bool> UpdateRuleAsync(RuleUpdateDto ruleDto)
        {
            ValidateRule(ruleDto.Conditions, ruleDto.Actions);
            var existingRule = await _context.Rules
                .Include(r => r.Conditions.Where(c => !c.IsDeleted))
                .Include(r => r.Actions.Where(a => !a.IsDeleted))
                .FirstOrDefaultAsync(r => r.RuleId == ruleDto.RuleId);

            if (existingRule == null || existingRule.IsDeleted) return false;
            // Rule is not tenant-filtered: its rule set decides who owns it. Another college's rule is "not found".
            if (await FindRuleSetForWriteAsync(existingRule.RuleSetId) == null) return false;

            // 1. Update Parent Fields
            existingRule.Name = ruleDto.Name;
            existingRule.Priority = ruleDto.Priority;
            existingRule.IsEnabled = ruleDto.IsEnabled;
            existingRule.StopOnSuccess = ruleDto.StopOnSuccess;
            existingRule.OrdinanceSymbol = ruleDto.OrdinanceSymbol;
            existingRule.UpdatedAt = DateTime.UtcNow;

            // 2. Reconcile Conditions
            var existingConditions = existingRule.Conditions.ToList();
            var incomingConditions = ruleDto.Conditions ?? new List<RuleConditionCreateDto>();

            // Track IDs processed to identify what to delete later
            var processedConditionIds = new HashSet<Guid>();

            foreach (var cDto in incomingConditions)
            {
                if (cDto.ConditionId.HasValue)
                {
                    var existingCond = existingConditions.FirstOrDefault(c => c.ConditionId == cDto.ConditionId.Value);
                    if (existingCond != null)
                    {
                        // UPDATE Existing
                        existingCond.FactName = cDto.FactName;
                        existingCond.Operator = cDto.Operator;
                        existingCond.Value = cDto.Value;
                        existingCond.UpdatedAt = DateTime.UtcNow;

                        processedConditionIds.Add(existingCond.ConditionId);
                        _context.Entry(existingCond).State = EntityState.Modified;
                        continue;
                    }
                }

                // INSERT New
                var newCondition = new RuleCondition
                {
                    ConditionId = Guid.NewGuid(),
                    FactName = cDto.FactName,
                    Operator = cDto.Operator,
                    Value = cDto.Value,
                    CreatedAt = DateTime.UtcNow,
                    RuleId = existingRule.RuleId
                };
                _context.RuleConditions.Add(newCondition);
            }

            // DELETE Missing
            foreach (var cond in existingConditions)
            {
                if (!processedConditionIds.Contains(cond.ConditionId))
                {
                    cond.IsDeleted = true;
                    cond.DeletedAt = DateTime.UtcNow;
                    _context.Entry(cond).State = EntityState.Modified;
                }
            }

            // 3. Reconcile Actions
            var existingActions = existingRule.Actions.ToList();
            var incomingActions = ruleDto.Actions ?? new List<RuleActionCreateDto>();
            var processedActionIds = new HashSet<Guid>();

            foreach (var aDto in incomingActions)
            {
                if (aDto.ActionId.HasValue)
                {
                    var existingAct = existingActions.FirstOrDefault(a => a.ActionId == aDto.ActionId.Value);
                    if (existingAct != null)
                    {
                        // UPDATE Existing
                        existingAct.ActionType = aDto.ActionType;
                        existingAct.CalculationMode = aDto.CalculationMode;
                        existingAct.Param1Type = aDto.Param1Type;
                        existingAct.Param1Value = aDto.Param1Value;
                        existingAct.Param2Type = aDto.Param2Type;
                        existingAct.Param2Value = aDto.Param2Value;
                        existingAct.MaxLimit = aDto.MaxLimit;
                        existingAct.Expression = aDto.Expression;
                        existingAct.MaxTargetCount = aDto.MaxTargetCount;
                        existingAct.AllOrNothing = aDto.AllOrNothing;
                        existingAct.GraceChart = aDto.GraceChart;
                        existingAct.Target = aDto.Target;
                        existingAct.UpdatedAt = DateTime.UtcNow;

                        processedActionIds.Add(existingAct.ActionId);
                        _context.Entry(existingAct).State = EntityState.Modified;
                        continue;
                    }
                }

                // INSERT New
                var newAction = new RuleAction
                {
                    ActionId = Guid.NewGuid(),
                    ActionType = aDto.ActionType,
                    CalculationMode = aDto.CalculationMode,
                    Param1Type = aDto.Param1Type,
                    Param1Value = aDto.Param1Value,
                    Param2Type = aDto.Param2Type,
                    Param2Value = aDto.Param2Value,
                    MaxLimit = aDto.MaxLimit,
                    Expression = aDto.Expression,
                    MaxTargetCount = aDto.MaxTargetCount,
                    AllOrNothing = aDto.AllOrNothing,
                    GraceChart = aDto.GraceChart,
                    Target = aDto.Target,
                    CreatedAt = DateTime.UtcNow,
                    RuleId = existingRule.RuleId
                };
                _context.RuleActions.Add(newAction);
            }

            // DELETE Missing Actions
            foreach (var act in existingActions)
            {
                if (!processedActionIds.Contains(act.ActionId))
                {
                    act.IsDeleted = true;
                    act.DeletedAt = DateTime.UtcNow;
                    _context.Entry(act).State = EntityState.Modified;
                }
            }

            await _context.SaveChangesAsync();
            return true;
        }
        public async Task<bool> DeleteRuleAsync(Guid ruleId)
        {
            var rule = await _context.Rules
                .Include(r => r.Conditions)
                .Include(r => r.Actions)
                .FirstOrDefaultAsync(r => r.RuleId == ruleId);

            if (rule == null || rule.IsDeleted) return false;
            // Rule is not tenant-filtered: its rule set decides who owns it. Another college's rule is "not found".
            if (await FindRuleSetForWriteAsync(rule.RuleSetId) == null) return false;

            // Soft Delete Parent
            rule.IsDeleted = true;
            rule.DeletedAt = DateTime.UtcNow;

            // Soft Delete Children - Conditions
            if (rule.Conditions != null)
            {
                foreach (var cond in rule.Conditions)
                {
                    // Only mark if not already deleted (optimization)
                    if (!cond.IsDeleted)
                    {
                        cond.IsDeleted = true;
                        cond.DeletedAt = DateTime.UtcNow;
                        _context.Entry(cond).State = EntityState.Modified;
                    }
                }
            }

            // Soft Delete Children - Actions
            if (rule.Actions != null)
            {
                foreach (var act in rule.Actions)
                {
                    if (!act.IsDeleted)
                    {
                        act.IsDeleted = true;
                        act.DeletedAt = DateTime.UtcNow;
                        _context.Entry(act).State = EntityState.Modified;
                    }
                }
            }

            _context.Rules.Update(rule);
            await _context.SaveChangesAsync();
            return true;
        }

        // === Metadata Methods ===
        public async Task<EngineMetadataDto> GetEngineMetadataAsync()
        {
            // Result-engine handlers, plus the assignment action. AllowExamAssignment has no result
            // handler by design (result processing skips unknown action types); it is interpreted
            // only by AtktRevalExamService, so it must be added here to be authorable in Ordinance.
            // The UI shows it only for KT/Reval rule sets.
            var actions = _engineRegistry.GetRegisteredActions().ToList();
            actions.Add(Services.AtktRevalExam.AtktRevalExamService.AllowExamAssignmentAction);

            // The configured head labels this college actually uses, so a rule author picks a real
            // head name from the Target multiselect instead of free-typing one that silently no-ops.
            var headTypes = await _context.SubjectCredits
                .Where(sc => !sc.IsDeleted && sc.HeadType != null && sc.HeadType != "")
                .Select(sc => sc.HeadType!)
                .Distinct()
                .OrderBy(h => h)
                .ToListAsync();

            var metadata = new EngineMetadataDto
            {
                Facts = _engineRegistry.GetRegisteredFacts().ToList(),
                Actions = actions,
                Operators = new List<string> { "==", "!=", ">", ">=", "<", "<=" },
                SubjectScopes = new List<string>
                {
                    "AllSubjects", "FailingSubjects", "PassingSubjects", "AbsentSubjects", "NotAttempted"
                },
                HeadTypes = headTypes
            };
            metadata.FactDetails = metadata.Facts.Select(GetFactDetail).ToList();
            metadata.ActionDetails = metadata.Actions.Select(GetActionDetail).ToList();

            return metadata;
        }
    }
}