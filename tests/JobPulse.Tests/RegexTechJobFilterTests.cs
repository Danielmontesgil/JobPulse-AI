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
    public void IsMatch_MatchingTechJobs_ReturnsTrue(string title, string description)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);

        Assert.True(filter.IsMatch(job));
    }

    [Theory]
    [InlineData("Praktikum Eventmanagement", "Planung von Events und Marketing")]
    [InlineData("Operations Coordinator", "Customer scheduling and field support")]
    [InlineData("Sales Manager (m/w/d)", "B2B enterprise sales in DACH")]
    public void IsMatch_NonTechJobs_ReturnsFalse(string title, string description)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);

        Assert.False(filter.IsMatch(job));
    }

    [Theory]
    [InlineData("Network Administrator", "Good communication skills and Internet access")]
    [InlineData("Marketing Specialist", "Going forward with cabinet and magnet campaigns")]
    public void IsMatch_WordBoundaryFalsePositives_ReturnsFalse(string title, string description)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);

        Assert.False(filter.IsMatch(job));
    }

    [Theory]
    [InlineData("Backend Developer C# / .NET", "Wir suchen einen Entwickler...")]
    [InlineData("Werkstudent Unity Developer", "English-speaking team")]
    public void IsMatch_ExcludedKeywords_ReturnsFalse(string title, string description)
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob(title, description);
        
        Assert.False(filter.IsMatch(job));
    }

    [Fact]
    public void IsMatch_EnglishJobWithGenderMarker_ReturnsTrue()
    {
        var filter = CreateDefaultFilter();
        var job = CreateJob("Backend Engineer (m/w/d)", "C# and ASP.NET Core");
        
        Assert.True(filter.IsMatch(job));
    }
        
    [Fact]
    public void IsMatch_EmptyOrWhitespaceKeywords_ReturnsFalse()
    {
        var options = Options.Create(new TechJobFilterOptions { Keywords = ["", "   "] });
        var filter = new RegexTechJobFilter(options);
        var job = CreateJob("Senior .NET Backend Engineer", "C# and Docker");

        Assert.False(filter.IsMatch(job));
    }
}
