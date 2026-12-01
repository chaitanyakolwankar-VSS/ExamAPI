using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ExamAPI.Models;
using ExamAPI.Services.Result.Engine.FactProviders;
using Xunit;

namespace ExamAPI.Tests
{
    public class NewFactProviderTests
    {
        private static SubjectCreditMaster Credit(string strategy, int? passPct, params (string head, string pass, string outOf)[] heads) =>
            new()
            {
                PassingStrategy = strategy,
                PassPercentage = passPct,
                Credits = heads.Select(h => new SubjectCredits { Head = h.head, HeadPass = h.pass, HeadOutOf = h.outOf }).ToList()
            };

        private static StudentMarks Mark(Guid subject, SubjectCreditMaster cm, string head, int? marks, string? grace = null) =>
            new() { Id = Guid.NewGuid(), SubjectId = subject, Head = head, Marks = marks, RawMarks = marks, Grace = grace, CreditMaster = cm };

        private static Task<double> Eval(ExamAPI.Services.Result.Engine.IFactProvider p, MarksMaster mm) => p.GetValueAsync(null, mm);

        [Fact]
        public async Task MarksNeeded_HeadWise_LargestAndTotal()
        {
            var s1 = Guid.NewGuid(); var s2 = Guid.NewGuid();
            var cm = Credit("HeadWise", null, ("H1", "20", "50"), ("H2", "20", "50"));
            var mm = new MarksMaster { StudentMarks = new List<StudentMarks>
            {
                Mark(s1, cm, "H1", 17), Mark(s1, cm, "H2", 25),
                Mark(s2, cm, "H1", 12), Mark(s2, cm, "H2", 20)
            } };
            Assert.Equal(8, await Eval(new MarksNeededLargestProvider(), mm));
            Assert.Equal(11, await Eval(new MarksNeededTotalProvider(), mm));
        }

        [Fact]
        public async Task MarksNeeded_NothingFailing_IsZero()
        {
            var s = Guid.NewGuid();
            var cm = Credit("HeadWise", null, ("H1", "20", "50"));
            var mm = new MarksMaster { StudentMarks = new List<StudentMarks> { Mark(s, cm, "H1", 30) } };
            Assert.Equal(0, await Eval(new MarksNeededLargestProvider(), mm));
            Assert.Equal(0, await Eval(new MarksNeededTotalProvider(), mm));
        }

        [Fact]
        public async Task MarksNeeded_AbsentHead_NeedsFullPass()
        {
            var s = Guid.NewGuid();
            var cm = Credit("HeadWise", null, ("H1", "20", "50"));
            var mm = new MarksMaster { StudentMarks = new List<StudentMarks> { Mark(s, cm, "H1", null) } };
            Assert.Equal(20, await Eval(new MarksNeededLargestProvider(), mm));
        }

        [Fact]
        public async Task MarksNeeded_Combined_UsesSubjectDeficitMinusGrace()
        {
            var s = Guid.NewGuid();
            var cm = Credit("Combined", 40, ("H1", "0", "50"), ("H2", "0", "50"));
            var mm = new MarksMaster
            {
                StudentMarks = new List<StudentMarks> { Mark(s, cm, "H1", 20), Mark(s, cm, "H2", 15) },
                SubjectResults = new List<StudentSubjectResult> { new() { SubjectId = s } }
            };
            Assert.Equal(5, await Eval(new MarksNeededLargestProvider(), mm));

            mm.SubjectResults!.First().GraceApplied = 3;
            Assert.Equal(2, await Eval(new MarksNeededTotalProvider(), mm));

            mm.SubjectResults!.First().GraceApplied = 5;
            Assert.Equal(0, await Eval(new MarksNeededLargestProvider(), mm));
        }

        [Fact]
        public async Task MarksNeeded_ReadsMarksAfterHeadGrace()
        {
            var s = Guid.NewGuid();
            var cm = Credit("HeadWise", null, ("H1", "20", "50"));
            var sm = Mark(s, cm, "H1", 17);
            var mm = new MarksMaster { StudentMarks = new List<StudentMarks> { sm } };
            Assert.Equal(3, await Eval(new MarksNeededTotalProvider(), mm));
            sm.Marks = 20; sm.Grace = "3$";
            Assert.Equal(0, await Eval(new MarksNeededTotalProvider(), mm));
        }

        [Theory]
        [InlineData("Sem-3", 0)]
        [InlineData("Sem-4", 1)]
        [InlineData("Sem-10", 1)]
        [InlineData(null, 0)]
        [InlineData("junk", 0)]
        public async Task IsEvenSemester_ParsesSemester(string? sem, double expected)
        {
            Assert.Equal(expected, await Eval(new IsEvenSemesterProvider(), new MarksMaster { SemesterId = sem }));
        }

        [Fact]
        public async Task GraceCounts_HashVersusAt_AndResolutionIgnored()
        {
            var s = Guid.NewGuid();
            var cm = Credit("HeadWise", null, ("H1", "20", "50"), ("H2", "20", "50"), ("H3", "20", "50"), ("H4", "20", "50"));
            var mm = new MarksMaster { StudentMarks = new List<StudentMarks>
            {
                Mark(s, cm, "H1", 20, "2#"), Mark(s, cm, "H2", 20, "1@"),
                Mark(s, cm, "H3", 20, "3^"), Mark(s, cm, "H4", 30)
            } };
            Assert.Equal(2, await Eval(new GraceGivenCountProvider(), mm));
            Assert.Equal(1, await Eval(new QuotaGraceGivenCountProvider(), mm));
        }

        [Fact]
        public async Task GraceCounts_CombinedSubject()
        {
            var s = Guid.NewGuid(); var t = Guid.NewGuid();
            var cm = Credit("Combined", 40, ("H1", "0", "50"), ("H2", "0", "50"));
            var mm = new MarksMaster
            {
                StudentMarks = new List<StudentMarks> { Mark(s, cm, "H1", 20), Mark(s, cm, "H2", 15), Mark(t, cm, "H1", 20), Mark(t, cm, "H2", 15) },
                SubjectResults = new List<StudentSubjectResult>
                {
                    new() { SubjectId = s, GraceApplied = 5, GraceSymbol = "#" },
                    new() { SubjectId = t, GraceApplied = 5, GraceSymbol = "@" }
                }
            };
            Assert.Equal(2, await Eval(new GraceGivenCountProvider(), mm));
            Assert.Equal(1, await Eval(new QuotaGraceGivenCountProvider(), mm));
        }
    }
}
