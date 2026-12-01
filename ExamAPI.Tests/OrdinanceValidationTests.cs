using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ExamAPI.Data;
using ExamAPI.DTOs;
using ExamAPI.Services.Ordinance;
using ExamAPI.Services.Result.Engine;
using ExamAPI.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Moq;
using Xunit;

namespace ExamAPI.Tests;

public sealed class OrdinanceValidationTests
{
    private sealed class StubFact : IFactProvider
    {
        public StubFact(string name) { FactName = name; }
        public string FactName { get; }
        public Task<double> GetValueAsync(ExamAPI.Models.StudentMaster? student, ExamAPI.Models.MarksMaster marksMaster) => Task.FromResult(0d);
    }

    private static OrdinanceService NewService(params IFactProvider[] facts)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var user = new Mock<ICurrentUser>();
        user.SetupGet(u => u.CollegeId).Returns(Guid.NewGuid());
        var ctx = new ApplicationDbContext(options, new Mock<IHttpContextAccessor>().Object, user.Object);
        return new OrdinanceService(ctx, new EngineRegistry(facts, Array.Empty<IActionHandler>()));
    }

    private static RuleConditionCreateDto Cond(string fact, string op, string value) => new() { FactName = fact, Operator = op, Value = value };

    private static string Fail(OrdinanceService s, RuleConditionCreateDto[]? c, RuleActionCreateDto[]? a = null) =>
        Assert.Throws<InvalidOperationException>(() => s.ValidateRule(c, a)).Message;

    private static RuleActionCreateDto Grace(Action<RuleActionCreateDto>? tweak = null)
    {
        var a = new RuleActionCreateDto { ActionType = "AddGrace", MaxLimit = 5 };
        tweak?.Invoke(a);
        return a;
    }

    [Fact]
    public void UnknownFact_IsRejected()
    {
        var s = NewService(new StubFact("FailedHeadCount"));
        var m = Fail(s, new[] { Cond("Bogus", "==", "1") });
        Assert.Contains("Condition 1", m);
        Assert.Contains("Bogus", m);
    }

    [Fact]
    public void UnknownOperator_IsRejected()
    {
        var s = NewService(new StubFact("FailedHeadCount"));
        Assert.Contains("comparison", Fail(s, new[] { Cond("FailedHeadCount", "=~", "3") }));
    }

    [Fact]
    public void NonNumericValue_IsRejected_WithLabel()
    {
        var s = NewService(new StubFact("FailedHeadCount"));
        var m = Fail(s, new[] { Cond("FailedHeadCount", ">", "abc") });
        Assert.Equal("Condition 1: 'Failing heads/subjects' needs a number, e.g. 3.", m);
    }

    [Fact]
    public void YesNoFact_AcceptsOnlyOneOrZero()
    {
        var s = NewService(new StubFact("IsAbsent"));
        s.ValidateRule(new[] { Cond("IsAbsent", "==", "1"), Cond("IsAbsent", "==", "0") }, null);
        Assert.Contains("1 for yes", Fail(s, new[] { Cond("IsAbsent", "==", "2") }));
        Assert.Contains("1 for yes", Fail(s, new[] { Cond("IsAbsent", "==", "yes") }));
    }

    [Fact]
    public void ValidConditions_Pass()
    {
        var s = NewService(new StubFact("FailedHeadCount"), new StubFact("Percentage"));
        s.ValidateRule(new[] { Cond("failedheadcount", "<=", "3"), Cond("Percentage", ">=", "45.5") }, new[] { Grace() });
    }

    [Fact]
    public void GraceChart_Validation()
    {
        string Err(string chart) => Assert.Throws<InvalidOperationException>(
            () => OrdinanceService.ValidateActions(new[] { Grace(a => a.GraceChart = chart) })).Message;

        OrdinanceService.ValidateActions(new[] { Grace(a => a.GraceChart = "[{\"upTo\":50,\"marks\":2},{\"upTo\":100,\"marks\":5},{\"upTo\":null,\"marks\":10}]") });
        Assert.Contains("not valid", Err("not json"));
        Assert.Contains("increasing", Err("[{\"upTo\":50,\"marks\":2},{\"upTo\":40,\"marks\":3}]"));
        Assert.Contains("negative", Err("[{\"upTo\":50,\"marks\":-1}]"));
        Assert.Contains("last", Err("[{\"upTo\":null,\"marks\":2},{\"upTo\":40,\"marks\":3}]"));
        Assert.Contains("last", Err("[{\"upTo\":null,\"marks\":2},{\"upTo\":null,\"marks\":3}]"));
    }

    [Fact]
    public void NegativeMaxTargetCount_IsRejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => OrdinanceService.ValidateActions(new[] { Grace(a => a.MaxTargetCount = -1) }));
        Assert.Contains("negative", ex.Message);
        OrdinanceService.ValidateActions(new[] { Grace(a => a.MaxTargetCount = 0) });
    }

    [Fact]
    public void AllOrNothing_OnlyForAddGrace()
    {
        OrdinanceService.ValidateActions(new[] { Grace(a => a.AllOrNothing = true) });
        var ex = Assert.Throws<InvalidOperationException>(() => OrdinanceService.ValidateActions(
            new[] { new RuleActionCreateDto { ActionType = "UpgradeGrade", AllOrNothing = true } }));
        Assert.Contains("All or nothing", ex.Message);
        Assert.Contains("Raise to the next grade", ex.Message);
    }

    [Fact]
    public void UnparseableExpression_IsRejected()
    {
        OrdinanceService.ValidateActions(new[] { Grace(a => a.Expression = "SubjectOutOf * 0.05") });
        var ex = Assert.Throws<InvalidOperationException>(
            () => OrdinanceService.ValidateActions(new[] { Grace(a => a.Expression = "SubjectOutOf * (") }));
        Assert.Contains("formula", ex.Message);
    }

    [Fact]
    public async Task Metadata_HasDetailsForEveryRegisteredFactAndAction()
    {
        // Every real fact provider in the assembly (FactName is a constant, so no ctor needed).
        var facts = typeof(IFactProvider).Assembly.GetTypes()
            .Where(t => typeof(IFactProvider).IsAssignableFrom(t) && t.IsClass && !t.IsAbstract)
            .Select(t => (IFactProvider)RuntimeHelpers.GetUninitializedObject(t))
            .GroupBy(f => f.FactName, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .Append(new StubFact("SomeUnknownFact"))
            .ToArray();
        var s = NewService(facts);

        var md = await s.GetEngineMetadataAsync();

        Assert.NotEmpty(md.Facts);
        foreach (var f in md.Facts)
        {
            var d = Assert.Single(md.FactDetails, x => x.Name == f);
            Assert.False(string.IsNullOrWhiteSpace(d.Label));
            Assert.Contains(d.ValueKind, new[] { "count", "marks", "percent", "yesno", "number" });
        }
        var unknown = md.FactDetails.Single(x => x.Name == "SomeUnknownFact");
        Assert.Equal("SomeUnknownFact", unknown.Label);
        Assert.Equal("number", unknown.ValueKind);
        Assert.Contains(md.ActionDetails, a => a.Name == "AllowExamAssignment" && a.Label == "Allow exam assignment");
        Assert.Equal(md.Actions.Count, md.ActionDetails.Count);
    }
}
