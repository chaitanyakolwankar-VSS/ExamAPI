using ExamAPI.Data;
using ExamAPI.DTOs;
using ExamAPI.Models;
using ExamAPI.Services.Ordinance;
using ExamAPI.Services.Result;
using ExamAPI.Services.Result.Engine;
using ExamAPI.Services.Result.Engine.ActionHandlers;
using ExamAPI.Services.Result.Engine.FactProviders;
using ExamAPI.Services.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ExamAPI.Tests;

/// <summary>"Test on a student": the preview shows what the saved rules do and saves nothing.</summary>
public sealed class OrdinancePreviewTests
{
    private const string Semester = "Sem-6";
    private const string Pattern = "NEP";
    private const string Seat = "6242014";

    private readonly ApplicationDbContext _context;
    private readonly EngineRegistry _registry;
    private readonly OrdinancePreviewService _preview;
    private readonly Guid _collegeId = Guid.NewGuid();
    private readonly Guid _courseId = Guid.NewGuid();
    private readonly Guid _examId = Guid.NewGuid();
    private readonly List<Rule> _rules = new();

    public OrdinancePreviewTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(user => user.CollegeId).Returns(_collegeId);
        _context = new ApplicationDbContext(options, new Mock<IHttpContextAccessor>().Object, currentUser.Object);
        _registry = new EngineRegistry(
            new IFactProvider[] { new FailedHeadCountProvider(), new FailedSubjectCountProvider() },
            new IActionHandler[] { new AddGraceHandler(), new SetResultHandler() });
        _preview = new OrdinancePreviewService(_context, _registry);

        _context.Exams.Add(new ExamMaster
        {
            ExamId = _examId, CollegeId = _collegeId, CourseId = _courseId,
            Name = "Sem 6 Regular", ExamType = "Regular", IsActive = true
        });
    }

    // ---- the autonomous "@" tiers (like the old GradeSphere chart rule) ----

    private Rule Tier(string name, int priority, int failing, decimal perUnit, decimal pool, int max, bool enabled = true) => new()
    {
        RuleId = Guid.NewGuid(), Name = name, Priority = priority, IsEnabled = enabled, OrdinanceSymbol = "@",
        Conditions = new List<RuleCondition>
        {
            new() { ConditionId = Guid.NewGuid(), FactName = "FailedHeadCount", Operator = "==", Value = failing.ToString() }
        },
        Actions = new List<RuleAction>
        {
            new()
            {
                ActionId = Guid.NewGuid(), ActionType = "AddGrace", Param1Type = "Value", Param1Value = perUnit,
                CalculationMode = "Fixed", MaxLimit = pool, MaxTargetCount = max, AllOrNothing = true
            }
        }
    };

    private void Seed(bool thirdTierEnabled, params int[] marks)
    {
        _rules.Add(Tier("Three failing", 1, 3, 2, 6, 3));
        _rules.Add(Tier("Two failing", 2, 2, 3, 6, 2));
        _rules.Add(Tier("One failing", 3, 1, 3, 3, 1, thirdTierEnabled));
        SeedWith(marks);
    }

    private void SeedWith(int[] marks)
    {
        _context.RuleSets.Add(new RuleSet
        {
            RuleSetId = Guid.NewGuid(), CollegeId = _collegeId, Name = "NEP Regular", ExamType = "Regular", IsActive = true,
            Pattern = new PatternMaster { PatternId = Guid.NewGuid(), PatternName = Pattern, CollegeId = _collegeId },
            GradeMaster = new GradeMaster
            {
                GradeMasterId = Guid.NewGuid(), Name = "Grades", CollegeId = _collegeId,
                Thresholds = new List<GradeThreshold>
                {
                    new() { ThresholdId = Guid.NewGuid(), MinPercentage = 0, MaxPercentage = 39.99m, Grade = "F", GradePoint = 0 },
                    new() { ThresholdId = Guid.NewGuid(), MinPercentage = 40, MaxPercentage = 100, Grade = "P", GradePoint = 4 }
                }
            },
            Rules = _rules
        });

        var student = new StudentMaster
        {
            StdMstId = Guid.NewGuid(), StudentId = "ST001", FirstName = "Asha", LastName = "Patil", CollegeId = _collegeId
        };
        _context.StudentMasters.Add(student);
        var mm = new MarksMaster
        {
            MarksId = Guid.NewGuid(), StudentID = student.StudentId, StdMstId = student.StdMstId, ExamId = _examId,
            SemesterId = Semester, Pattern = Pattern, CollegeId = _collegeId, SeatNo = Seat, StudentMarks = new List<StudentMarks>()
        };
        _context.MarksMasters.Add(mm);

        for (var i = 0; i < marks.Length; i++)
        {
            var subjectId = Guid.NewGuid();
            var creditsId = Guid.NewGuid();
            _context.SubjectMasters.Add(new SubjectMaster
            {
                SubjectId = subjectId, SubjectCode = $"CSC60{i + 1}", Name = $"Subject {i + 1}", CourseId = _courseId,
                SemId = Semester, Pattern = Pattern, CollegeId = _collegeId
            });
            _context.SubjectCreditMasters.Add(new SubjectCreditMaster
            {
                CreditsId = creditsId, SubjectId = subjectId, CollegeId = _collegeId, TotalCredits = "4",
                PassingStrategy = PassingStrategies.HeadWise
            });
            _context.SubjectCredits.Add(new SubjectCredits
            {
                Id = Guid.NewGuid(), CreditsId = creditsId, Head = "H1", HeadType = "ESE", HeadOutOf = "100", HeadPass = "40"
            });
            var row = new StudentMarks
            {
                Id = Guid.NewGuid(), MarksId = mm.MarksId, SubjectId = subjectId, CreditsId = creditsId, Head = "H1",
                RawMarks = marks[i], Marks = marks[i]
            };
            mm.StudentMarks.Add(row);
            _context.StudentMarks.Add(row);
        }
        _context.SaveChanges();
    }

    private async Task<OrdinancePreviewDto> RunAsync(string seat = Seat)
    {
        var outcome = await _preview.PreviewAsync(_examId, seat, _collegeId);
        Assert.True(outcome.Response.Success, outcome.Response.Message);
        return outcome.Response.Data!;
    }

    // ------------------------------------------------------------------ tests

    [Fact]
    public async Task Three_failing_short_1_2_2_all_get_grace_and_the_student_passes()
    {
        Seed(true, 39, 38, 38);

        var data = await RunAsync();

        Assert.Equal("Asha Patil", data.StudentName);
        Assert.Equal("Sem 6 Regular", data.ExamName);
        Assert.Equal("NEP Regular", data.RuleSetName);
        Assert.Equal("Fail", data.ResultBefore);
        Assert.Equal("Pass", data.ResultAfter);
        Assert.Equal(new int?[] { 39, 38, 38 }, data.Subjects.Select(s => s.Heads.Single().MarksBefore).ToArray());
        Assert.Equal(new int?[] { 40, 40, 40 }, data.Subjects.Select(s => s.Heads.Single().MarksAfter).ToArray());
        Assert.Equal(new[] { "1@", "2@", "2@" }, data.Subjects.Select(s => s.Heads.Single().Grace).ToArray());
        Assert.All(data.Subjects, s => { Assert.False(s.PassedBefore); Assert.True(s.PassedAfter); });

        var rule = data.Rules.Single(r => r.Name == "Three failing");
        Assert.True(rule.Applied);
        Assert.Equal("Gave 1@ to CSC601 ESE, 2@ to CSC602 ESE, 2@ to CSC603 ESE", rule.Effect);
        var cond = Assert.Single(rule.Conditions);
        Assert.Equal("Failing heads/subjects", cond.Label);
        Assert.Equal(3, cond.Actual);
        Assert.True(cond.Met);
    }

    [Fact]
    public async Task A_condition_that_is_not_met_says_what_it_needed()
    {
        Seed(true, 39, 38, 38);

        var rule = (await RunAsync()).Rules.Single(r => r.Name == "Two failing");

        Assert.False(rule.Applied);
        Assert.Equal("Not applied: Failing heads/subjects is 3, needs to be 2", rule.Effect);
        Assert.False(rule.Conditions.Single().Met);
    }

    [Fact]
    public async Task Two_failing_with_one_short_5_is_refused_by_all_or_nothing()
    {
        Seed(true, 39, 35, 80);

        var data = await RunAsync();

        var rule = data.Rules.Single(r => r.Name == "Two failing");
        Assert.False(rule.Applied);
        Assert.Equal("Not applied (all or nothing): CSC602 ESE needs 5 marks, the limit is 3 per head/subject", rule.Effect);
        Assert.Equal(new int?[] { 39, 35, 80 }, data.Subjects.Select(s => s.Heads.Single().MarksAfter).ToArray());
        Assert.Equal("Fail", data.ResultAfter);
        Assert.Equal("Fail", data.ResultBefore);
    }

    [Fact]
    public async Task A_disabled_rule_is_listed_as_disabled_and_does_nothing()
    {
        Seed(false, 37, 80, 80);

        var data = await RunAsync();

        var rule = data.Rules.Single(r => r.Name == "One failing");
        Assert.False(rule.Enabled);
        Assert.False(rule.Applied);
        Assert.Equal("Disabled", rule.Effect);
        Assert.Equal(37, data.Subjects.First(s => s.Code == "CSC601").Heads.Single().MarksAfter);
        Assert.Equal("Fail", data.ResultAfter);
    }

    [Fact]
    public async Task Preview_saves_nothing()
    {
        Seed(true, 39, 38, 38);

        await RunAsync();

        var marks = await _context.StudentMarks.AsNoTracking().ToListAsync();
        Assert.Equal(new int?[] { 39, 38, 38 }, marks.OrderByDescending(m => m.Marks).Select(m => m.Marks).ToArray());
        Assert.All(marks, m => { Assert.Equal(m.Marks, m.RawMarks); Assert.Null(m.Grace); });
        Assert.Empty(await _context.StudentSubjectResults.AsNoTracking().ToListAsync());
        Assert.Empty(await _context.StudentsOverallResults.AsNoTracking().ToListAsync());
        var mm = await _context.MarksMasters.AsNoTracking().SingleAsync();
        Assert.Null(mm.OverallRemark);
        Assert.Null(mm.SGPI);
    }

    [Fact]
    public async Task Preview_reaches_the_same_marks_and_verdict_as_a_real_processing_run()
    {
        Seed(true, 39, 38, 38);
        var data = await RunAsync();

        var response = await new ResultService(_context, _registry).ProcessResultsAsync(new ProcessResultRequest
        {
            BranchId = _courseId, ExamId = _examId, SemId = Semester, Pattern = Pattern
        }, _collegeId);
        Assert.True(response.Success, response.Message);

        var marks = await _context.StudentMarks.AsNoTracking().Include(m => m.Subject).ToListAsync();
        foreach (var subject in data.Subjects)
        {
            var saved = marks.Single(m => m.Subject!.SubjectCode == subject.Code);
            Assert.Equal(saved.Marks, subject.Heads.Single().MarksAfter);
            Assert.Equal(saved.Grace, subject.Heads.Single().Grace);
        }
        var mm = await _context.MarksMasters.AsNoTracking().SingleAsync();
        Assert.Equal(mm.OverallRemark, data.ResultAfter);
        Assert.Equal(mm.SGPI, data.SgpiAfter);
        var results = await _context.StudentSubjectResults.AsNoTracking().Include(r => r.Subject).ToListAsync();
        Assert.All(data.Subjects, s => Assert.Equal(results.Single(r => r.Subject!.SubjectCode == s.Code).IsPassed, s.PassedAfter));
    }

    [Fact]
    public async Task Another_colleges_exam_is_refused_and_an_unknown_seat_is_reported()
    {
        Seed(true, 39, 38, 38);

        var other = await _preview.PreviewAsync(_examId, Seat, Guid.NewGuid());
        Assert.False(other.Response.Success);
        Assert.True(other.NotFound);

        var unknown = await _preview.PreviewAsync(_examId, "9999999", _collegeId);
        Assert.False(unknown.Response.Success);
        Assert.True(unknown.NotFound);
        Assert.Equal("No student with seat number 9999999 in this exam.", unknown.Response.Message);
    }
}
