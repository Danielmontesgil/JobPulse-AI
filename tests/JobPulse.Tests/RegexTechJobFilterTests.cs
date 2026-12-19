using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.Extensions.Options;

namespace JobPulse.Tests;

public class RegexTechJobFilterTests
{
    private static RegexTechJobFilter CreateDefaultFilter()
    {
        var options = Options.Create(new TechJobFilterOptions
        {
            Keywords = ["C#", ".NET", "Backend", "Docker", "Go", "Software Engineer", "Unity"],
            ExcludeKeywords = ["Wir suchen", "Werkstudent", "Praktikum"]
        });
        return new RegexTechJobFilter(options);
    }

    private static JobPosting CreateJob(string title, string description = "") => new()
    {
        Id = Guid.NewGuid(),
        Source = "Arbeitnow",
        ExternalId = Guid.NewGuid().ToString(),
        Title = title,
        Company = "Test GmbH",
        Location = "Berlin",
        Url = "https://example.com/job",
        Description = description
    };

    [Theory]
    [InlineData("Senior .NET Backend Engineer", "")]
    [InlineData("Software Engineer", "Experience with C# and PostgreSQL")]
    [InlineData("Platform Developer", "We run microservices in Docker containers")]
    public void Evaluate_MatchingTechJobs_ReturnsMatchWithNullReason(string title, string description)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);

        var result = filter.Evaluate(job);

        Assert.True(result.IsMatch);
        Assert.Null(result.Reason);
    }

    [Theory]
    [InlineData("Operations Coordinator", "Customer scheduling and field support")]
    [InlineData("Sales Manager (m/w/d)", "B2B enterprise sales in DACH")]
    public void Evaluate_NonTechJobs_ReturnsNoMatchingKeywordReason(string title, string description)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);

        var result = filter.Evaluate(job);

        Assert.False(result.IsMatch);
        Assert.Equal("No matching tech keyword", result.Reason);
    }

    [Theory]
    [InlineData("Network Administrator", "Good communication skills and Internet access")]
    [InlineData("Marketing Specialist", "Going forward with cabinet and magnet campaigns")]
    public void Evaluate_WordBoundaryFalsePositives_ReturnsFalse(string title, string description)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);

        var result = filter.Evaluate(job);

        Assert.False(result.IsMatch);
        Assert.Equal("No matching tech keyword", result.Reason);
    }

    [Theory]
    [InlineData("Backend Developer C# / .NET", "Wir suchen einen Entwickler...", "Excluded by: Wir suchen")]
    [InlineData("Werkstudent Unity Developer", "English-speaking team", "Excluded by: Werkstudent")]
    [InlineData("Praktikum Eventmanagement", "Planung von Events", "Excluded by: Praktikum")]
    public void Evaluate_ExcludedKeywords_ReturnsFalseWithMatchedKeywordReason(string title, string description, string expectedReason)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);

        var result = filter.Evaluate(job);

        Assert.False(result.IsMatch);
        Assert.Equal(expectedReason, result.Reason);
    }

    [Fact]
    public void Evaluate_EnglishJobWithGenderMarker_ReturnsTrue()
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob("Backend Engineer (m/w/d)", "C# and ASP.NET Core");

        var result = filter.Evaluate(job);

        Assert.True(result.IsMatch);
        Assert.Null(result.Reason);
    }

    [Fact]
    public void Evaluate_EmptyOrWhitespaceKeywords_ReturnsFalseWithNotConfiguredReason()
    {
        var options = Options.Create(new TechJobFilterOptions { Keywords = ["", "   "] });
        var filter = new RegexTechJobFilter(options);
        var job = CreateJob("Senior .NET Backend Engineer", "C# and Docker");

        var result = filter.Evaluate(job);

        Assert.False(result.IsMatch);
        Assert.Equal("No tech keywords configured", result.Reason);
    }

    [Fact]
    public void Evaluate_WithCandidateProfile_OverridesDefaultKeywordsAndRefreshesWhenUpdatedAtChanges()
    {
        var filter = CreateDefaultFilter(); // Default has C#, .NET, etc., NOT Rust
        var rustJob = CreateJob("Backend Engineer", "Building services in Rust and Tokio");
        var pythonJob = CreateJob("Data Engineer", "Building pipelines in Python");

        var profileV1 = new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Summary = "Rust engineer",
            Keywords = ["Rust"],
            ExcludeKeywords = ["Junior"],
            UpdatedAt = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero)
        };

        Assert.True(filter.Evaluate(rustJob, profileV1).IsMatch);
        Assert.False(filter.Evaluate(pythonJob, profileV1).IsMatch);

        var juniorRustJob = CreateJob("Junior Rust Developer", "Rust services");
        var excluded = filter.Evaluate(juniorRustJob, profileV1);
        Assert.False(excluded.IsMatch);
        Assert.Equal("Excluded by: Junior", excluded.Reason);

        var profileV2 = new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Summary = "Python engineer",
            Keywords = ["Python"],
            ExcludeKeywords = [],
            UpdatedAt = new DateTimeOffset(2026, 12, 19, 11, 0, 0, TimeSpan.Zero)
        };

        Assert.False(filter.Evaluate(rustJob, profileV2).IsMatch);
        Assert.True(filter.Evaluate(pythonJob, profileV2).IsMatch);

        // Same UpdatedAt as profileV2, different keywords — fingerprint cache must still refresh
        var profileV3SameTimestamp = new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Summary = "Go engineer",
            Keywords = ["Golang"],
            ExcludeKeywords = [],
            UpdatedAt = profileV2.UpdatedAt
        };
        var goJob = CreateJob("Backend Engineer", "Golang microservices");
        Assert.True(filter.Evaluate(goJob, profileV3SameTimestamp).IsMatch);
        Assert.False(filter.Evaluate(pythonJob, profileV3SameTimestamp).IsMatch);
    }

    [Fact]
    public void Evaluate_WithProfileEmptyKeywords_FallsBackToDefaultConfig()
    {
        var filter = CreateDefaultFilter();
        var dotnetJob = CreateJob("Backend Engineer", "C# and .NET");
        var emptyProfile = new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Summary = "Engineer",
            Keywords = []
        };

        var result = filter.Evaluate(dotnetJob, emptyProfile);

        Assert.True(result.IsMatch);
        Assert.Null(result.Reason);
    }
}
