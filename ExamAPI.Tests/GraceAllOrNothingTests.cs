using ExamAPI.Models;
using ExamAPI.Services.Result.Engine;
using ExamAPI.Services.Result.Engine.ActionHandlers;
using Xunit;

namespace ExamAPI.Tests
{
    /// <summary>AddGrace AllOrNothing (autonomous "@" rule, old GradeSphere chart rule) and GraceChart.</summary>
    public class GraceAllOrNothingTests
    {
        private const string Chart =
            "[{\"upTo\":50,\"marks\":2},{\"upTo\":100,\"marks\":3},{\"upTo\":150,\"marks\":4},{\"upTo\":200,\"marks\":5}," +
            "{\"upTo\":250,\"marks\":6},{\"upTo\":300,\"marks\":7},{\"upTo\":350,\"marks\":8},{\"upTo\":400,\"marks\":9},{\"upTo\":null,\"marks\":10}]";

        private static SubjectCreditMaster HeadWiseSingle() => new()
        {
            PassingStrategy = PassingStrategies.HeadWise,
            Credits = new List<SubjectCredits> { new() { Head = "H1", HeadType = "ESE", HeadOutOf = "100", HeadPass = "40" } }
        };

        private static SubjectCreditMaster HeadWise6040() => new()
        {
            PassingStrategy = PassingStrategies.HeadWise,
            Credits = new List<SubjectCredits> { new() { Head = "H1", HeadType = "ESE", HeadOutOf = "60", HeadPass = "24" } }
        };

        private static SubjectCreditMaster Combined6040() => new()
        {
            PassingStrategy = PassingStrategies.Combined,
            PassPercentage = 40,
            Credits = new List<SubjectCredits>
            {
                new() { Head = "H1", HeadType = "ESE", HeadOutOf = "60", HeadPass = "24" },
                new() { Head = "H2", HeadType = "IA", HeadOutOf = "40", HeadPass = "16" }
            }
        };

        private static StudentMarks Mark(Guid subject, string head, int? marks, SubjectCreditMaster credit, bool absent = false) => new()
        {
            SubjectId = subject, Head = head, RawMarks = marks, Marks = marks, IsAbsent = absent, CreditMaster = credit
        };

        /// <summary>One single-head subject per entry, pass 40 of 100. Null = absent.</summary>
        private static MarksMaster Singles(params int?[] marks)
        {
            var list = new List<StudentMarks>();
            foreach (var m in marks)
                list.Add(Mark(Guid.NewGuid(), "H1", m, HeadWiseSingle(), absent: m == null));
            return Wrap(list);
        }

        private static MarksMaster Wrap(List<StudentMarks> marks) => new()
        {
            Pattern = "NEP",
            StudentMarks = marks,
            SubjectResults = marks.Select(m => m.SubjectId!.Value).Distinct()
                .Select(id => new StudentSubjectResult { SubjectId = id }).ToList()
        };

        private static RuleAction Aon(decimal perUnit, decimal pool, int max) => new()
        {
            ActionType = "AddGrace",
            Param1Type = "Value",
            Param1Value = perUnit,
            CalculationMode = "Fixed",
            MaxLimit = pool,
            MaxTargetCount = max,
            AllOrNothing = true
        };

        private static async Task RunAt(MarksMaster mm)
        {
            var handler = new AddGraceHandler();
            await handler.ExecuteAsync(mm, Aon(2, 6, 3), "@");
            await handler.ExecuteAsync(mm, Aon(3, 6, 2), "@");
            await handler.ExecuteAsync(mm, Aon(3, 3, 1), "@");
        }

        private static int[] Marks(MarksMaster mm) => mm.StudentMarks!.Select(m => m.Marks ?? -1).ToArray();

        [Fact]
        public async Task At_ThreeFailing_ShortOneTwoTwo_AllGraced()
        {
            var mm = Singles(39, 38, 38);
            await RunAt(mm);
            Assert.Equal(new[] { 40, 40, 40 }, Marks(mm));
            Assert.Equal(new[] { "1@", "2@", "2@" }, mm.StudentMarks!.Select(m => m.Grace).ToArray());
        }

        [Fact]
        public async Task At_ThreeFailing_OneShortFive_NothingGraced()
        {
            var mm = Singles(39, 39, 35);
            await RunAt(mm);
            Assert.Equal(new[] { 39, 39, 35 }, Marks(mm));
            Assert.All(mm.StudentMarks!, m => Assert.Null(m.Grace));
        }

        [Fact]
        public async Task At_TwoFailing_ShortThreeThree_AllGraced()
        {
            var mm = Singles(37, 37, 60);
            await RunAt(mm);
            Assert.Equal(new[] { 40, 40, 60 }, Marks(mm));
            Assert.Equal("3@", mm.StudentMarks!.First().Grace);
            Assert.Null(mm.StudentMarks!.Last().Grace);
        }

        [Fact]
        public async Task At_OneFailing_ShortThree_Graced()
        {
            var mm = Singles(37, 60);
            await RunAt(mm);
            Assert.Equal(new[] { 40, 60 }, Marks(mm));
        }

        [Fact]
        public async Task At_FourFailing_CountExceedsMax_NothingGraced()
        {
            var mm = Singles(39, 39, 39, 39);
            await RunAt(mm);
            Assert.Equal(new[] { 39, 39, 39, 39 }, Marks(mm));
        }

        [Fact]
        public async Task At_AbsentHeadAmongFailing_NothingGraced()
        {
            var mm = Singles(39, 39, null);
            await RunAt(mm);
            Assert.Equal(39, mm.StudentMarks!.First().Marks);
            Assert.Equal(39, mm.StudentMarks!.Skip(1).First().Marks);
            Assert.Null(mm.StudentMarks!.Last().Marks);
            Assert.All(mm.StudentMarks!, m => Assert.Null(m.Grace));
        }

        [Fact]
        public async Task At_ResolvedHeadAmongFailing_NothingGraced()
        {
            var mm = Singles(39, 39);
            mm.StudentMarks!.Last().Resolution = 1;
            await RunAt(mm);
            Assert.Null(mm.StudentMarks!.First().Grace);
        }

        [Fact]
        public async Task Chart_HeadOutOf60_LimitThree_ShortThreeGraced_ShortFourNothing()
        {
            var action = new RuleAction { ActionType = "AddGrace", MaxLimit = 5, AllOrNothing = true, GraceChart = Chart };

            var ok = Wrap(new List<StudentMarks> { Mark(Guid.NewGuid(), "H1", 21, HeadWise6040()) });
            await new AddGraceHandler().ExecuteAsync(ok, action, "$");
            Assert.Equal(24, ok.StudentMarks!.Single().Marks);
            Assert.Equal("3$", ok.StudentMarks!.Single().Grace);

            var no = Wrap(new List<StudentMarks> { Mark(Guid.NewGuid(), "H1", 20, HeadWise6040()) });
            await new AddGraceHandler().ExecuteAsync(no, action, "$");
            Assert.Equal(20, no.StudentMarks!.Single().Marks);
            Assert.Null(no.StudentMarks!.Single().Grace);
        }

        private static List<StudentMarks> Combined(Guid id, int ese, int ia) => new()
        {
            Mark(id, "H1", ese, Combined6040()),
            Mark(id, "H2", ia, Combined6040())
        };

        [Fact]
        public async Task Combined_TwoFailingSubjects_BothGraced()
        {
            var a = Guid.NewGuid();
            var b = Guid.NewGuid();
            // Totals 37 and 38 against a required 40.
            var mm = Wrap(Combined(a, 20, 17).Concat(Combined(b, 25, 13)).ToList());
            var action = new RuleAction { ActionType = "AddGrace", MaxLimit = 8, AllOrNothing = true, GraceChart = Chart };

            await new AddGraceHandler().ExecuteAsync(mm, action, "@");

            Assert.Equal(3, mm.SubjectResults!.Single(r => r.SubjectId == a).GraceApplied);
            Assert.Equal(2, mm.SubjectResults!.Single(r => r.SubjectId == b).GraceApplied);
            Assert.All(mm.SubjectResults!, r => Assert.Equal("@", r.GraceSymbol));
        }

        [Fact]
        public async Task Combined_OneShortFour_NothingForEither()
        {
            var a = Guid.NewGuid();
            var b = Guid.NewGuid();
            var mm = Wrap(Combined(a, 20, 17).Concat(Combined(b, 20, 16)).ToList());
            var action = new RuleAction { ActionType = "AddGrace", MaxLimit = 8, AllOrNothing = true, GraceChart = Chart };

            await new AddGraceHandler().ExecuteAsync(mm, action, "@");

            Assert.All(mm.SubjectResults!, r => Assert.Equal(0, r.GraceApplied));
            Assert.All(mm.SubjectResults!, r => Assert.Null(r.GraceSymbol));
        }

        [Fact]
        public async Task Mixed_HeadWiseAndCombined_BothCounted()
        {
            var hw = Guid.NewGuid();
            var cb = Guid.NewGuid();
            var marks = new List<StudentMarks> { Mark(hw, "H1", 22, HeadWise6040()) };
            marks.AddRange(Combined(cb, 20, 17));

            var mm = Wrap(marks);
            var capped = new RuleAction { ActionType = "AddGrace", MaxLimit = 8, MaxTargetCount = 1, AllOrNothing = true, GraceChart = Chart };
            await new AddGraceHandler().ExecuteAsync(mm, capped, "@");
            Assert.Equal(22, mm.StudentMarks!.First().Marks);
            Assert.Equal(0, mm.SubjectResults!.Single(r => r.SubjectId == cb).GraceApplied);

            var open = new RuleAction { ActionType = "AddGrace", MaxLimit = 8, MaxTargetCount = 2, AllOrNothing = true, GraceChart = Chart };
            await new AddGraceHandler().ExecuteAsync(mm, open, "@");
            Assert.Equal(24, mm.StudentMarks!.First().Marks);
            Assert.Equal(3, mm.SubjectResults!.Single(r => r.SubjectId == cb).GraceApplied);
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("[{\"upTo\":\"abc\",\"marks\":2}]")]
        [InlineData("{\"upTo\":50}")]
        [InlineData("[]")]
        public async Task MalformedChart_GrantsNothing_NoException(string chart)
        {
            var mm = Wrap(new List<StudentMarks> { Mark(Guid.NewGuid(), "H1", 21, HeadWise6040()) });
            var action = new RuleAction { ActionType = "AddGrace", MaxLimit = 5, AllOrNothing = false, GraceChart = chart };

            var ex = await Record.ExceptionAsync(() => new AddGraceHandler().ExecuteAsync(mm, action, "$"));

            Assert.Null(ex);
            Assert.Equal(21, mm.StudentMarks!.Single().Marks);
            Assert.Null(mm.StudentMarks!.Single().Grace);
        }

        [Fact]
        public async Task WithoutAllOrNothing_PartialGraceStillApplies()
        {
            var mm = Singles(39, 38, 35);
            var action = Aon(2, 6, 3);
            action.AllOrNothing = false;

            await new AddGraceHandler().ExecuteAsync(mm, action, "@");

            Assert.Equal(new[] { 40, 40, 35 }, Marks(mm));
        }
    }
}
