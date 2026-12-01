using System.Text.Json;
using ExamAPI.Models;

namespace ExamAPI.Services.Billing
{
    /// <summary>
    /// Parses BillingPriceSet.RulesJson and resolves University of Mumbai Circular No. 56788 (2025-26)
    /// remuneration rates on the server.
    /// </summary>
    public static class PdfPriceSetRules
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        /// <summary>
        /// Default Circular No. 56788 (2025-26) rate matrix serialized as JSON.
        /// </summary>
        public static readonly string DefaultRulesJson = JsonSerializer.Serialize(new
        {
            conductByHours = new
            {
                chief_conductor = new { threeHrs = 220m, twoHrs = 147m, oneHr = 73m },
                joint_chief_conductor = new { threeHrs = 165m, twoHrs = 110m, oneHr = 55m },
                senior_supervisor = new { threeHrs = 165m, twoHrs = 110m, oneHr = 55m },
                understudy_supervisor = new { threeHrs = 115m, twoHrs = 110m, oneHr = 38m },
                junior_supervisor = new { threeHrs = 115m, twoHrs = 77m, oneHr = 38m },
                clerk_accountant = new { threeHrs = 165m, twoHrs = 110m, oneHr = 55m },
                peon_waterman = new { threeHrs = 44m, twoHrs = 29m, oneHr = 15m },
                bell_boy_allied = new { threeHrs = 33m, twoHrs = 22m, oneHr = 11m }
            },
            nep = new
            {
                paperSetting = new
                {
                    upTo2CrInt = 88m, upTo2CrExt = 132m, over2CrInt = 176m, over2CrExt = 264m, pet = 550m,
                    translationUpTo2CrInt = 55m, translationUpTo2CrExt = 83m, translationOver2CrInt = 110m, translationOver2CrExt = 165m,
                    proofUpTo2CrInt = 22m, proofUpTo2CrExt = 33m, proofOver2CrInt = 44m, proofOver2CrExt = 66m,
                    modelAnswerUpTo2CrInt = 66m, modelAnswerUpTo2CrExt = 99m, modelAnswerOver2CrInt = 132m, modelAnswerOver2CrExt = 198m
                },
                assessment = new
                {
                    ug2CrInt = 4m, ug2CrExt = 5m, ugOver2CrInt = 7m, ugOver2CrExt = 11m,
                    pg2CrInt = 4m, pg2CrExt = 7m, pgOver2CrInt = 9m, pgOver2CrExt = 13m
                },
                moderation = new
                {
                    ug2CrInt = 4m, ug2CrExt = 7m, ugOver2CrInt = 9m, ugOver2CrExt = 13m,
                    pg2CrInt = 5m, pg2CrExt = 8m, pgOver2CrInt = 11m, pgOver2CrExt = 16m
                },
                revaluation = new
                {
                    ugOver2CrInt = 7m, ugOver2CrExt = 13m, pg2CrExt = 8m, pgOver2CrExt = 16m
                },
                projectViva2Cr = 82m,
                projectVivaOver2Cr = 165m
            },
            nonNep = new
            {
                paperSettingUgPg = 440m,
                paperSettingPet = 550m,
                translationUgPg = 275m,
                proofUgPg = 110m,
                modelAnswerUgPg = 330m,
                ugAssessment = new { m100_3h = 16m, m75_80_3h = 16m, m75_80_2_5h = 12m, m40_60_2h = 8m },
                ugModeration = new { m100_3h = 20m, m75_80_3h = 20m, m75_80_2_5h = 15m, m40_60_2h = 10m },
                pgAssessment = new { m100_3h = 20m, m75_80_3h = 20m, m75_80_2_5h = 15m, m40_60_2h = 10m },
                pgModeration = new { m100_3h = 24m, m75_80_3h = 24m, m75_80_2_5h = 18m, m40_60_2h = 12m },
                capAllowance = 175m,
                capMinAb_3h = 25,
                capMinAb_2_5h = 30,
                capMinAb_2h = 40,
                internalAssessment = 4m,
                revaluation = 25m,
                projectVivaEach = 150m
            },
            pharmacy = new
            {
                practicalOralFySyTyInt = 11m,
                practicalOralFySyTyExt = 11m,
                practicalOralFinalUgInt = 14m,
                practicalOralFinalUgExt = 14m,
                practicalOralPgInt = 33m,
                practicalOralPgExt = 33m,
                dissertationAssessmentInt = 50m,
                dissertationAssessmentExt = 50m,
                dissertationVivaInt = 50m,
                dissertationVivaExt = 50m,
                mpharmThesisVivaInt = 550m,
                mpharmThesisVivaExt = 1100m
            },
            labSupport = new
            {
                expertAssistant = 110m,
                laboratoryAssistant = 88m,
                attendant = 55m,
                peon = 44m
            },
            allowances = new
            {
                localTravel = 220m,
                meetingAllowance = 275m,
                capOfflineDirector = 2.20m,
                capOfflineCoordinator = 1.65m,
                capOfflineClerk = 1.10m,
                capOfflinePeon = 0.55m,
                capOfflineContingency = 0.55m,
                capOnlineDirector = 1.00m,
                capOnlineItCoordinator = 1.00m,
                capOnlineAttendant = 0.50m,
                depdsPrincipal = 6m,
                depdsItCoordinator = 6m,
                depdsPeon = 3m,
                depdsPrinting = 55m
            }
        });

        public static JsonElement? ParseRules(string? rulesJson)
        {
            var json = string.IsNullOrWhiteSpace(rulesJson) ? DefaultRulesJson : rulesJson;
            try
            {
                using var doc = JsonDocument.Parse(json);
                return doc.RootElement.Clone();
            }
            catch
            {
                return null;
            }
        }

        private static bool TryGetDecimal(JsonElement? root, string path, out decimal value)
        {
            value = 0m;
            if (root == null) return false;
            var cur = root.Value;
            foreach (var seg in path.Split('.'))
            {
                if (cur.ValueKind != JsonValueKind.Object) return false;
                bool found = false;
                foreach (var prop in cur.EnumerateObject())
                {
                    if (string.Equals(prop.Name, seg, StringComparison.OrdinalIgnoreCase))
                    {
                        cur = prop.Value;
                        found = true;
                        break;
                    }
                }
                if (!found) return false;
            }
            if (cur.ValueKind == JsonValueKind.Number && cur.TryGetDecimal(out var val))
            {
                value = val;
                return true;
            }
            return false;
        }

        private static decimal GetDecimal(JsonElement? root, string path, decimal fallback)
        {
            return TryGetDecimal(root, path, out var val) ? val : fallback;
        }

        private static string HourField(string? examHours) => examHours switch
        {
            "1h" => "oneHr",
            "2h" => "twoHrs",
            "2.5h" => "twoHrs",
            _ => "threeHrs"
        };

        public static decimal ResolveConductRate(BillingPriceSet priceSet, string roleKey, string? examHours, decimal fallback, string? curriculumType = null, string? programLevel = null)
        {
            if (string.IsNullOrWhiteSpace(priceSet.RulesJson))
            {
                return fallback;
            }
            var root = ParseRules(priceSet.RulesJson);
            var currKey = string.IsNullOrWhiteSpace(curriculumType) ? "Non-NEP" : curriculumType.Trim();
            var lvlKey = string.IsNullOrWhiteSpace(programLevel) ? "UG" : programLevel.Trim();
            var hrsKey = string.IsNullOrWhiteSpace(examHours) ? "3h" : examHours.Trim();
            if (TryGetDecimal(root, $"conductRatesByKey.{currKey}.{lvlKey}.{hrsKey}.{roleKey}", out var dynamicVal))
            {
                return dynamicVal;
            }

            var hField = HourField(examHours);
            var nonNepVal = GetDecimal(root, $"conductByHours.{roleKey}.{hField}", fallback);
            if (string.Equals(curriculumType, "NEP", StringComparison.OrdinalIgnoreCase))
            {
                return GetDecimal(root, $"nepConductByHours.{roleKey}.{hField}", nonNepVal);
            }
            return nonNepVal;
        }

        public static decimal ResolveTheoryRate(
            BillingPriceSet priceSet,
            string? curriculumType,
            string? programLevel,
            string? examHours,
            string? creditTier,
            string? marksTier,
            bool isModerator,
            bool isExternal)
        {
            if (string.IsNullOrWhiteSpace(priceSet.RulesJson))
            {
                return isModerator ? priceSet.ModerationRate : priceSet.TheoryAssessmentRate;
            }

            var root = ParseRules(priceSet.RulesJson);
            var currKey = string.IsNullOrWhiteSpace(curriculumType) ? "Non-NEP" : curriculumType.Trim();
            var lvlKey = string.IsNullOrWhiteSpace(programLevel) ? "UG" : programLevel.Trim();
            var hrsKey = string.IsNullOrWhiteSpace(examHours) ? "3h" : examHours.Trim();
            var matrixField = isModerator ? "moderation" : "assessment";
            if (TryGetDecimal(root, $"evalMatrixByCurriculumLevelHours.{currKey}.{lvlKey}.{hrsKey}.{matrixField}", out var matrixRate))
            {
                return matrixRate;
            }
            if (!isModerator)
            {
                if (TryGetDecimal(root, $"subjectEvalByCurriculumLevelHours.{currKey}.{lvlKey}.{hrsKey}.theoryBooks", out var subjLvlRate))
                {
                    return subjLvlRate;
                }
                if (TryGetDecimal(root, $"subjectEvalByCurriculumHours.{currKey}.{hrsKey}.theoryBooks", out var subjHrRate))
                {
                    return subjHrRate;
                }
            }

            var isNep = string.Equals(curriculumType, "NEP", StringComparison.OrdinalIgnoreCase);
            var isPg = string.Equals(programLevel, "PG", StringComparison.OrdinalIgnoreCase);

            if (isNep)
            {
                var kind = isModerator ? "moderation" : "assessment";
                var level = isPg ? "pg" : "ug";
                var cr = string.Equals(creditTier, "upTo2", StringComparison.OrdinalIgnoreCase) ? "2Cr" : "Over2Cr";
                var ext = isExternal ? "Ext" : "Int";
                var fallback = isModerator ? priceSet.ModerationRate : priceSet.TheoryAssessmentRate;
                return GetDecimal(root, $"nep.{kind}.{level}{cr}{ext}", fallback);
            }
            else
            {
                var group = (isPg ? "pg" : "ug") + (isModerator ? "Moderation" : "Assessment");
                var tier = marksTier switch
                {
                    "40_60" => "m40_60_2h",
                    "75_80_2_5h" => "m75_80_2_5h",
                    "75_80" => examHours == "2.5h" || examHours == "2h" ? "m75_80_2_5h" : "m75_80_3h",
                    _ => examHours switch
                    {
                        "1h" or "2h" => "m40_60_2h",
                        "2.5h" => "m75_80_2_5h",
                        _ => "m100_3h"
                    }
                };
                var fallback = isModerator ? priceSet.ModerationRate : priceSet.TheoryAssessmentRate;
                return GetDecimal(root, $"nonNep.{group}.{tier}", fallback);
            }
        }

        public static decimal ResolveLabOrRoleRate(
            BillingPriceSet priceSet,
            string roleKey,
            string? curriculumType,
            string? programLevel,
            string? examHours,
            string? creditTier,
            bool isExternal)
        {
            var root = ParseRules(priceSet.RulesJson);
            var isNep = string.Equals(curriculumType, "NEP", StringComparison.OrdinalIgnoreCase);
            var isPg = string.Equals(programLevel, "PG", StringComparison.OrdinalIgnoreCase);

            // Check customRoles defined in RulesJson first
            if (root != null && root.Value.TryGetProperty("customRoles", out var customArr) && customArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var cr in customArr.EnumerateArray())
                {
                    if (cr.TryGetProperty("id", out var idProp) && string.Equals(idProp.GetString(), roleKey, StringComparison.OrdinalIgnoreCase))
                    {
                        var customCurrKey = string.IsNullOrWhiteSpace(curriculumType) ? "Non-NEP" : curriculumType.Trim();
                        if (cr.TryGetProperty("ratesByCurriculum", out var rbcProp) &&
                            rbcProp.ValueKind == JsonValueKind.Object &&
                            rbcProp.TryGetProperty(customCurrKey, out var currRateProp) &&
                            currRateProp.TryGetDecimal(out var currCustomRate))
                        {
                            return currCustomRate;
                        }
                        var ratePropName = isNep ? "nepRate" : "nonNepRate";
                        if (cr.TryGetProperty(ratePropName, out var rProp) && rProp.TryGetDecimal(out var customRate))
                        {
                            return customRate;
                        }
                    }
                }
            }

            var currKey = string.IsNullOrWhiteSpace(curriculumType) ? "Non-NEP" : curriculumType.Trim();
            var lvlKey = string.IsNullOrWhiteSpace(programLevel) ? "UG" : programLevel.Trim();
            var hrsKey = string.IsNullOrWhiteSpace(examHours) ? "3h" : examHours.Trim();

            decimal GetPharmDecimal(string section, string field, decimal defVal)
            {
                if (TryGetDecimal(root, $"pharmacyByCurriculumLevelHours.{currKey}.{lvlKey}.{hrsKey}.{section}.{field}", out var v1)) return v1;
                if (TryGetDecimal(root, $"pharmacyByCurriculumHours.{currKey}.{hrsKey}.{section}.{field}", out var v2)) return v2;
                return GetDecimal(root, $"{section}.{field}", defVal);
            }

            return roleKey switch
            {
                "chief_conductor" => ResolveConductRate(priceSet, "chief_conductor", examHours, 220m, curriculumType, programLevel),
                "joint_chief_conductor" => ResolveConductRate(priceSet, "joint_chief_conductor", examHours, 165m, curriculumType, programLevel),
                "senior_supervisor" => ResolveConductRate(priceSet, "senior_supervisor", examHours, priceSet.SeniorSupRate, curriculumType, programLevel),
                "understudy_supervisor" => ResolveConductRate(priceSet, "understudy_supervisor", examHours, 115m, curriculumType, programLevel),
                "junior_supervisor" => ResolveConductRate(priceSet, "junior_supervisor", examHours, priceSet.JuniorSupRate, curriculumType, programLevel),
                "peon_waterman" => ResolveConductRate(priceSet, "peon_waterman", examHours, 44m, curriculumType, programLevel),
                "bell_boy_allied" => ResolveConductRate(priceSet, "bell_boy_allied", examHours, 33m, curriculumType, programLevel),
                "paper_setter" => TryGetDecimal(root, $"evalMatrixByCurriculumLevelHours.{currKey}.{lvlKey}.{hrsKey}.paperSetting", out var dynPaperSet)
                    ? dynPaperSet
                    : (isNep
                        ? GetDecimal(root, $"nep.paperSetting.{(string.Equals(creditTier, "upTo2", StringComparison.OrdinalIgnoreCase) ? "upTo2Cr" : "over2Cr")}{(isExternal ? "Ext" : "Int")}", 176m)
                        : GetDecimal(root, "nonNep.paperSettingUgPg", 440m)),
                "internal_examiner" => ResolveTheoryRate(priceSet, curriculumType, programLevel, examHours, creditTier, null, false, false),
                "external_examiner" => ResolveTheoryRate(priceSet, curriculumType, programLevel, examHours, creditTier, null, false, true),
                "moderator" => ResolveTheoryRate(priceSet, curriculumType, programLevel, examHours, creditTier, null, true, isExternal),
                "revaluation" => TryGetDecimal(root, $"evalMatrixByCurriculumLevelHours.{currKey}.{lvlKey}.{hrsKey}.revaluation", out var dynReval)
                    ? dynReval
                    : (isNep
                        ? (isPg
                            ? (isExternal
                                ? (string.Equals(creditTier, "upTo2", StringComparison.OrdinalIgnoreCase)
                                    ? GetDecimal(root, "nep.revaluation.pg2CrExt", 8m)
                                    : GetDecimal(root, "nep.revaluation.pgOver2CrExt", 16m))
                                : GetDecimal(root, "nep.revaluation.ugOver2CrInt", 7m))
                            : (isExternal
                                ? GetDecimal(root, "nep.revaluation.ugOver2CrExt", 13m)
                                : GetDecimal(root, "nep.revaluation.ugOver2CrInt", 7m)))
                        : GetDecimal(root, "nonNep.revaluation", 25m)),
                "expert_assistant" => GetPharmDecimal("labSupport", "expertAssistant", 110m),
                "lab_assistant" => GetPharmDecimal("labSupport", "laboratoryAssistant", 88m),
                "lab_attendant" => GetPharmDecimal("labSupport", "attendant", 55m),
                "clerk_accountant" => ResolveConductRate(priceSet, "clerk_accountant", examHours, 165m, curriculumType, programLevel),
                "lab_peon" => GetPharmDecimal("labSupport", "peon", 44m),
                "meeting_allowance" => GetPharmDecimal("allowances", "meetingAllowance", 275m),
                "mpharm_thesis_viva" => GetPharmDecimal("pharmacy", isExternal ? "mpharmThesisVivaExt" : "mpharmThesisVivaInt", isExternal ? 1100m : 550m),
                "mpharm_dissertation" => GetPharmDecimal("pharmacy", isExternal ? "dissertationAssessmentExt" : "dissertationAssessmentInt", 50m),
                "mpharm_dissertation_viva" => GetPharmDecimal("pharmacy", isExternal ? "dissertationVivaExt" : "dissertationVivaInt", 50m),
                "practical_ug_final" => GetPharmDecimal("pharmacy", isExternal ? "practicalOralFinalUgExt" : "practicalOralFinalUgInt", 14m),
                "practical_pg" => GetPharmDecimal("pharmacy", isExternal ? "practicalOralPgExt" : "practicalOralPgInt", 33m),
                _ => isPg ? 33m : priceSet.PracticalRate
            };
        }

        public static decimal ComputeAdditionalDutiesTotal(
            BillingPriceSet priceSet,
            string? additionalDutiesJson,
            string? curriculumType,
            string? programLevel,
            string? examHours,
            string? creditTier,
            bool isExternal)
        {
            if (string.IsNullOrWhiteSpace(additionalDutiesJson)) return 0m;
            try
            {
                using var doc = JsonDocument.Parse(additionalDutiesJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return 0m;

                decimal total = 0m;
                var slottedRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (doc.RootElement.TryGetProperty("__slots", out var slotsObj) && slotsObj.ValueKind == JsonValueKind.Object)
                {
                    foreach (var roleProp in slotsObj.EnumerateObject())
                    {
                        if (roleProp.Value.ValueKind != JsonValueKind.Array) continue;
                        slottedRoles.Add(roleProp.Name);
                        foreach (var slot in roleProp.Value.EnumerateArray())
                        {
                            if (slot.ValueKind != JsonValueKind.Object) continue;
                            decimal cnt = 0m;
                            if (slot.TryGetProperty("count", out var cntProp) && cntProp.ValueKind == JsonValueKind.Number)
                            {
                                cntProp.TryGetDecimal(out cnt);
                            }
                            if (cnt <= 0m) continue;

                            var sCurr = slot.TryGetProperty("curriculum", out var cProp) && cProp.ValueKind == JsonValueKind.String
                                ? cProp.GetString()
                                : curriculumType;
                            var sLvl = slot.TryGetProperty("level", out var lProp) && lProp.ValueKind == JsonValueKind.String
                                ? lProp.GetString()
                                : programLevel;
                            var sHrs = slot.TryGetProperty("hours", out var hProp) && hProp.ValueKind == JsonValueKind.String
                                ? hProp.GetString()
                                : examHours;

                            var rate = ResolveLabOrRoleRate(
                                priceSet,
                                roleProp.Name,
                                string.IsNullOrWhiteSpace(sCurr) ? curriculumType : sCurr,
                                string.IsNullOrWhiteSpace(sLvl) ? programLevel : sLvl,
                                string.IsNullOrWhiteSpace(sHrs) ? examHours : sHrs,
                                creditTier,
                                isExternal);
                            total += cnt * rate;
                        }
                    }
                }

                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Name.StartsWith("__", StringComparison.Ordinal)) continue;
                    if (slottedRoles.Contains(prop.Name)) continue;
                    if (prop.Value.ValueKind != JsonValueKind.Number) continue;
                    if (!prop.Value.TryGetDecimal(out var cnt) || cnt <= 0m) continue;

                    var rate = ResolveLabOrRoleRate(priceSet, prop.Name, curriculumType, programLevel, examHours, creditTier, isExternal);
                    total += cnt * rate;
                }

                return total;
            }
            catch
            {
                return 0m;
            }
        }
    }
}

