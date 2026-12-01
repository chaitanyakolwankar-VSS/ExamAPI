using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ExamAPI.Data;
using ExamAPI.Models;
using ExamAPI.Services.Billing;
using ExamAPI.Services.Email;
using ExamAPI.Services.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace ExamAPI.Tests;

/// <summary>
/// Test Suite for Examination Remuneration and Billing System:
/// - Verifies prefix isolation between External Moderators ('MOD/') and College Staff ('STF/').
/// - Verifies sequential uniqueness without bill number collisions.
/// - Verifies claim approval immutability and lifetime constants (6-day renewable window).
/// - Verifies price set persistence and multi-rate configurations.
/// </summary>
public sealed class BillingServiceTests
{
    private readonly Guid _collegeId = Guid.NewGuid();
    private readonly ApplicationDbContext _context;
    private readonly BillingService _service;
    private readonly Mock<IEmailService> _emailMock = new();

    public BillingServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(u => u.CollegeId).Returns(_collegeId);

        _context = new ApplicationDbContext(options, new Mock<IHttpContextAccessor>().Object, currentUser.Object);
        _service = new BillingService(_context, _emailMock.Object, NullLogger<BillingService>.Instance);

        _context.Colleges.Add(new College
        {
            CollegeId = _collegeId,
            Name = "VIVA Institute of Technology",
            CollegeCode = "VIT",
            CollegeCenter = "Virar",
            ContactEmail = "office@viva.edu",
            ContactPhone = "0250-123456"
        });
        _context.SaveChanges();
    }

    [Fact]
    public async Task GetNextUniqueBillNo_Generates_Correct_Prefixes_For_Staff_And_Moderators()
    {
        // Arrange
        var currentYear = DateTime.UtcNow.Year;

        // Act
        var stfBillNo = await _service.GetNextUniqueBillNoAsync("staff", _collegeId);
        var modBillNo = await _service.GetNextUniqueBillNoAsync("moderator", _collegeId);

        // Assert: Each role receives its dedicated prefix and standard 3-digit sequence
        Assert.Equal($"STF/{currentYear}/001", stfBillNo);
        Assert.Equal($"MOD/{currentYear}/001", modBillNo);
    }

    [Fact]
    public async Task BillNumbers_Are_Independent_And_Do_Not_Interfere_Between_Types()
    {
        // Arrange: Pre-populate existing staff bills and moderator bills
        var currentYear = DateTime.UtcNow.Year;

        _context.StaffBillingClaims.Add(new StaffBillingClaim
        {
            Id = Guid.NewGuid(),
            CollegeId = _collegeId,
            Token = "token-stf-1",
            SavedBillNo = $"STF/{currentYear}/005",
            DutyChartId = Guid.NewGuid(),
            Status = "APPROVED",
            GrandTotal = 3500
        });

        _context.StaffBillingClaims.Add(new StaffBillingClaim
        {
            Id = Guid.NewGuid(),
            CollegeId = _collegeId,
            Token = "token-mod-1",
            SavedBillNo = $"MOD/{currentYear}/002",
            DutyChartId = Guid.NewGuid(),
            Status = "APPROVED",
            GrandTotal = 2400
        });

        await _context.SaveChangesAsync();

        // Act
        var nextStfNo = await _service.GetNextUniqueBillNoAsync("staff", _collegeId);
        var nextModNo = await _service.GetNextUniqueBillNoAsync("moderator", _collegeId);

        // Assert: Staff increments to 006, Moderator increments to 003 independently
        Assert.Equal($"STF/{currentYear}/006", nextStfNo);
        Assert.Equal($"MOD/{currentYear}/003", nextModNo);
    }

    [Fact]
    public void LinkLifetime_Constants_Are_Correctly_Configured()
    {
        // Approved downloadable bill links are active for 6 days
        Assert.Equal(TimeSpan.FromDays(6), BillingService.ApprovedLinkLifetime);

        // Claim submission links are active for 14 days
        Assert.Equal(TimeSpan.FromDays(14), BillingService.ClaimLinkLifetime);
    }

    [Fact]
    public async Task ApproveClaim_Sets_Approved_Status_And_Generates_Unique_BillNo()
    {
        // Arrange
        var currentYear = DateTime.UtcNow.Year;
        var claimId = Guid.NewGuid();
        var claim = new StaffBillingClaim
        {
            Id = claimId,
            CollegeId = _collegeId,
            Token = "claim-token-approve-test",
            DutyChartId = Guid.NewGuid(),
            Status = "SUBMITTED",
            AttendedSeniorSupDays = 2,
            SeniorSupRate = 250,
            AttendedJuniorSupDays = 1,
            JuniorSupRate = 150,
            GrandTotal = 650
        };

        _context.StaffBillingClaims.Add(claim);
        await _context.SaveChangesAsync();

        // Act
        var approved = await _service.ApproveClaimAsync(claimId, "Principal Dr. Rao", "https://portal.gradesphere.app");

        // Assert
        Assert.Equal("APPROVED", approved.Status);
        Assert.NotNull(approved.ApprovedAt);
        Assert.Equal("Principal Dr. Rao", approved.ApprovedBy);
        Assert.StartsWith($"STF/{currentYear}/", approved.SavedBillNo);
    }

    [Fact]
    public async Task ApproveClaim_Preserves_Existing_BillNo_If_Already_Assigned()
    {
        // Arrange
        var currentYear = DateTime.UtcNow.Year;
        var existingBillNo = $"STF/{currentYear}/088";
        var claimId = Guid.NewGuid();
        var claim = new StaffBillingClaim
        {
            Id = claimId,
            CollegeId = _collegeId,
            Token = "claim-token-existing-no",
            DutyChartId = Guid.NewGuid(),
            Status = "SUBMITTED",
            SavedBillNo = existingBillNo,
            GrandTotal = 4200
        };

        _context.StaffBillingClaims.Add(claim);
        await _context.SaveChangesAsync();

        // Act: Re-approve
        var approved = await _service.ApproveClaimAsync(claimId, "Exam Incharge", "https://portal.gradesphere.app");

        // Assert: Bill number must be strictly retained
        Assert.Equal(existingBillNo, approved.SavedBillNo);
    }

    [Fact]
    public async Task PriceSet_Can_Be_Saved_And_Set_As_Default()
    {
        // Arrange
        var customPriceSet = new BillingPriceSet
        {
            Id = Guid.NewGuid(),
            CollegeId = _collegeId,
            Name = "Senior Faculty & Moderation Set 2026",
            SeniorSupRate = 300,
            JuniorSupRate = 200,
            TheoryAssessmentRate = 20,
            ModerationRate = 25,
            IsDefault = true,
            ShowPricingToStaff = true
        };

        // Act
        var saved = await _service.SavePriceSetAsync(customPriceSet);
        var allSets = await _service.GetPriceSetsAsync();

        // Assert
        Assert.NotNull(saved);
        Assert.Equal("Senior Faculty & Moderation Set 2026", saved.Name);
        Assert.True(saved.IsDefault);
        Assert.Contains(allSets, s => s.Id == customPriceSet.Id);
    }

    [Fact]
    public async Task UpdateClaimByAdmin_WithExternalRates_CalculatesTotal670_AndPersistsPriceSet()
    {
        // Arrange: Price Set for External Visiting Panel
        var extPriceSet = new BillingPriceSet
        {
            Id = Guid.NewGuid(),
            CollegeId = _collegeId,
            Name = "External / Visiting Panel Rates",
            SeniorSupRate = 400,
            JuniorSupRate = 250,
            TheoryAssessmentRate = 20,
            ModerationRate = 25,
            TwRate = 8,
            PracticalRate = 15,
            OralRate = 15,
            ProjectOralRate = 35,
            MeRate = 150,
            TtRate = 5
        };
        _context.BillingPriceSets.Add(extPriceSet);

        var claimId = Guid.NewGuid();
        var initialClaim = new StaffBillingClaim
        {
            Id = claimId,
            CollegeId = _collegeId,
            Token = "clm_external_test_670",
            StaffName = "Mrs. Asha Gharat",
            RoleType = "supervisor",
            Status = "SUBMITTED",
            AttendedSeniorSupDays = 1,
            SeniorSupRate = 400,
            AttendedJuniorSupDays = 1,
            JuniorSupRate = 250,
            PriceSetId = extPriceSet.Id,
            GrandTotal = 650
        };
        _context.StaffBillingClaims.Add(initialClaim);
        await _context.SaveChangesAsync();

        // Act: Admin updates claim with 1 Theory Book ("ABC") @ ₹20
        var claimUpdate = new StaffBillingClaim
        {
            Id = claimId,
            StaffName = "Mrs. Asha Gharat",
            RoleType = "supervisor",
            AttendedSeniorSupDays = 1,
            SeniorSupRate = 400,
            AttendedJuniorSupDays = 1,
            JuniorSupRate = 250,
            PriceSetId = extPriceSet.Id
        };
        var items = new List<StaffBillItem>
        {
            new()
            {
                SubjectName = "ABC",
                Semester = "Sem-3",
                TheoryCount = 1,
                TheoryRate = 20
            }
        };

        var result = await _service.UpdateClaimByAdminAsync(claimId, null, claimUpdate, items);

        // Assert: 1 Sr @ 400 + 1 Jr @ 250 + 1 Theory @ 20 = 670
        Assert.Equal(670m, result.GrandTotal);
        Assert.Equal(extPriceSet.Id, result.PriceSetId);
        Assert.Equal("External / Visiting Panel Rates", result.PriceSetName);
        Assert.Single(result.PaperItems);
        Assert.Equal(20m, result.PaperItems.First().ItemSubtotal);
    }

    [Fact]
    public async Task UpdateClaimByAdmin_WithStandardAndPGRates_Calculates_ExpectedTotals()
    {
        // 1. Test Standard Rates: 1 Sr @ 250 + 1 Jr @ 150 + 1 Theory @ 16 = 416
        var stdClaimId = Guid.NewGuid();
        var stdClaim = new StaffBillingClaim
        {
            Id = stdClaimId,
            CollegeId = _collegeId,
            Token = "clm_std_test_416",
            StaffName = "Prof. Amit Sawant",
            RoleType = "supervisor",
            Status = "SUBMITTED",
            AttendedSeniorSupDays = 1,
            SeniorSupRate = 250,
            AttendedJuniorSupDays = 1,
            JuniorSupRate = 150
        };
        var stdItems = new List<StaffBillItem>
        {
            new() { SubjectName = "Machine Design", Semester = "Sem-5", TheoryCount = 1, TheoryRate = 16 }
        };

        var stdResult = await _service.UpdateClaimByAdminAsync(stdClaimId, null, stdClaim, stdItems);
        Assert.Equal(416m, stdResult.GrandTotal);

        // 2. Test PG Rates: 1 Sr @ 350 + 1 Jr @ 200 + 1 Theory @ 24 = 574
        var pgClaimId = Guid.NewGuid();
        var pgClaim = new StaffBillingClaim
        {
            Id = pgClaimId,
            CollegeId = _collegeId,
            Token = "clm_pg_test_574",
            StaffName = "Dr. Anand S. Kulkarni",
            RoleType = "supervisor",
            Status = "SUBMITTED",
            AttendedSeniorSupDays = 1,
            SeniorSupRate = 350,
            AttendedJuniorSupDays = 1,
            JuniorSupRate = 200
        };
        var pgItems = new List<StaffBillItem>
        {
            new() { SubjectName = "Advanced Algorithms", Semester = "Sem-1", TheoryCount = 1, TheoryRate = 24 }
        };

        var pgResult = await _service.UpdateClaimByAdminAsync(pgClaimId, null, pgClaim, pgItems);
        Assert.Equal(574m, pgResult.GrandTotal);
    }

    [Fact]
    public async Task UpdateClaimByAdmin_ThrowsException_WhenClaimIsAlreadyApproved()
    {
        // Arrange
        var approvedClaimId = Guid.NewGuid();
        var approvedClaim = new StaffBillingClaim
        {
            Id = approvedClaimId,
            CollegeId = _collegeId,
            Token = "clm_approved_locked",
            StaffName = "Dr. Anand S. Kulkarni",
            Status = "APPROVED",
            GrandTotal = 574,
            SavedBillNo = "STF/2026/002"
        };
        _context.StaffBillingClaims.Add(approvedClaim);
        await _context.SaveChangesAsync();

        var update = new StaffBillingClaim
        {
            Id = approvedClaimId,
            StaffName = "Dr. Anand S. Kulkarni",
            AttendedSeniorSupDays = 5,
            SeniorSupRate = 500
        };

        // Act & Assert: Modifying an approved claim must fail with InvalidOperationException
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.UpdateClaimByAdminAsync(approvedClaimId, null, update, new List<StaffBillItem>()));

        Assert.Contains("already been approved and locked", ex.Message);
    }
}

