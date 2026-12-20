using JobPulse.Api.Data;
using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobPulse.Tests;

public class JobApplicationServiceTests
{
    private static JobPulseDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<JobPulseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new JobPulseDbContext(options);
    }

    private static JobPosting MakeJob(string title, string company, int score = 80) => new()
    {
        Id = Guid.NewGuid(),
        Source = "Himalayas",
        ExternalId = Guid.NewGuid().ToString(),
        Title = title,
        Company = company,
        Location = "Germany",
        Remote = true,
        MatchScore = score,
        Url = "https://example.com/" + Guid.NewGuid(),
        Description = "C# .NET backend"
    };

    [Theory]
    [InlineData("Saved", ApplicationStatus.Saved)]
    [InlineData("applied", ApplicationStatus.Applied)]
    [InlineData("  INTERVIEW ", ApplicationStatus.Interview)]
    [InlineData("Offer", ApplicationStatus.Offer)]
    [InlineData("Rejected", ApplicationStatus.Rejected)]
    public void TryParseStatus_ValidStrings_ReturnsTrue(string input, ApplicationStatus expected)
    {
        var ok = JobApplicationService.TryParseStatus(input, out var parsed);

        Assert.True(ok);
        Assert.Equal(expected, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Unknown")]
    [InlineData("1")]
    [InlineData("99")]
    public void TryParseStatus_InvalidOrNumericStrings_ReturnsFalse(string? input)
    {
        var ok = JobApplicationService.TryParseStatus(input, out _);

        Assert.False(ok);
    }

    [Fact]
    public async Task UpsertAsync_NonExistentJob_ReturnsNull()
    {
        await using var db = CreateInMemoryDb();
        var service = new JobApplicationService(db, NullLogger<JobApplicationService>.Instance);

        var result = await service.UpsertAsync(Guid.NewGuid(), ApplicationStatus.Applied, "Notes", null);

        Assert.Null(result);
        Assert.Equal(0, await db.JobApplications.CountAsync());
    }

    [Fact]
    public async Task UpsertAsync_AutoSetsAppliedAtOnAppliedAndPreservesAcrossTransitions()
    {
        await using var db = CreateInMemoryDb();
        var job = MakeJob("Senior Tools Engineer", "Companion Group Ltd", 75);
        db.JobPostings.Add(job);
        await db.SaveChangesAsync();

        var service = new JobApplicationService(db, NullLogger<JobApplicationService>.Instance);

        var saved = await service.UpsertAsync(job.Id, ApplicationStatus.Saved, "  Interesting role  ", null);
        Assert.NotNull(saved);
        Assert.Equal("Saved", saved!.Status);
        Assert.Equal("Interesting role", saved.Notes);
        Assert.Null(saved.AppliedAt);

        var applied = await service.UpsertAsync(job.Id, ApplicationStatus.Applied, "Applied via Recruitee", null);
        Assert.NotNull(applied);
        Assert.Equal("Applied", applied!.Status);
        Assert.NotNull(applied.AppliedAt);
        var originalAppliedAt = applied.AppliedAt;

        var interview = await service.UpsertAsync(job.Id, ApplicationStatus.Interview, "Tech screen scheduled", null);
        Assert.NotNull(interview);
        Assert.Equal("Interview", interview!.Status);
        Assert.Equal(originalAppliedAt, interview.AppliedAt);
        Assert.Equal(1, await db.JobApplications.CountAsync());
    }

    [Fact]
    public async Task UpsertAsync_ExplicitNonUtcAppliedAt_NormalizesToUtcAndNullNotesPreservesExisting()
    {
        await using var db = CreateInMemoryDb();
        var job = MakeJob("Software Engineer, Backend", "Strike", 75);
        db.JobPostings.Add(job);
        await db.SaveChangesAsync();

        var service = new JobApplicationService(db, NullLogger<JobApplicationService>.Instance);
        var cetTime = new DateTimeOffset(2026, 12, 19, 19, 0, 0, TimeSpan.FromHours(1));

        var result = await service.UpsertAsync(job.Id, ApplicationStatus.Applied, "Applied on Greenhouse", cetTime);

        Assert.NotNull(result);
        Assert.Equal(TimeSpan.Zero, result!.AppliedAt!.Value.Offset);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero), result.AppliedAt);

        // Omitting notes (null) preserves existing notes; explicit "" clears them
        var interview = await service.UpsertAsync(job.Id, ApplicationStatus.Interview, null, null);
        Assert.Equal("Applied on Greenhouse", interview!.Notes);

        var cleared = await service.UpsertAsync(job.Id, ApplicationStatus.Interview, "", null);
        Assert.Null(cleared!.Notes);
    }

    [Fact]
    public async Task ListAsync_JoinsJobPostingMetadataAndFiltersByStatus()
    {
        await using var db = CreateInMemoryDb();
        var job1 = MakeJob("Senior Tools Engineer", "Companion Group Ltd", 75);
        var job2 = MakeJob("Software Engineer", "J.D. Power", 85);
        db.JobPostings.AddRange(job1, job2);
        await db.SaveChangesAsync();

        var service = new JobApplicationService(db, NullLogger<JobApplicationService>.Instance);
        await service.UpsertAsync(job1.Id, ApplicationStatus.Applied, "Sent CV", null);
        await service.UpsertAsync(job2.Id, ApplicationStatus.Rejected, "UK remote only", null);

        var all = await service.ListAsync();
        Assert.Equal(2, all.Count);

        var appliedOnly = await service.ListAsync(ApplicationStatus.Applied);
        var single = Assert.Single(appliedOnly);
        Assert.Equal(job1.Id, single.JobPostingId);
        Assert.Equal("Senior Tools Engineer", single.JobTitle);
        Assert.Equal("Companion Group Ltd", single.Company);
        Assert.Equal("Applied", single.Status);
        Assert.Equal(75, single.MatchScore);
    }
}
