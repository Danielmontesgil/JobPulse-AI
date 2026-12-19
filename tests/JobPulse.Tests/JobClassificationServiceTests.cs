using JobPulse.Api.Data;
using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobPulse.Tests;

public class JobClassificationServiceTests
{
    private sealed class FakeJobClassifier : IJobClassifier
    {
        private readonly Func<JobPosting, JobClassification> _responder;
        public FakeJobClassifier(Func<JobPosting, JobClassification> responder)
        {
            _responder = responder;
        }
        
        public Task<JobClassification> ClassifyAsync(JobPosting job, CandidateProfile? profile = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_responder(job));
        }
    }
    
    private static JobPulseDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<JobPulseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new JobPulseDbContext(options);
    }

    [Fact]
    public async Task PersistenceTest()
    {
        await using var db = CreateInMemoryDb();
        db.JobPostings.AddRange(new List<JobPosting>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Praktikum Eventmanagement",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "Planung von Events und Marketing"
            },
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Software Engineer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "Experience with C# and PostgreSQL"
            }
        });
        
        await db.SaveChangesAsync();

        var filter = new RegexTechJobFilter(Options.Create(new TechJobFilterOptions
            { Keywords = ["C#", ".NET", "Software Engineer"] }));

        var jobClassifier = new FakeJobClassifier((_) =>  new JobClassification(
            RequiresGerman: false,
            TechStack: ["C#", "PostgreSQL"],
            CloudProvider: "AWS",
            MatchScore: 85,
            MissingSkills: [],
            Summary: "Good .NET fit"));

        var classificationService =
            new JobClassificationService(db, filter, jobClassifier, NullLogger<JobClassificationService>.Instance);

        var result = await classificationService.ClassifyPendingAsync();
        
        Assert.Equal(1, result.FilteredOut);
        Assert.Equal(1, result.Classified);
        Assert.Equal(0, result.Failed);
        var marketing = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Praktikum Eventmanagement");
        Assert.Equal(0, marketing?.MatchScore);
        Assert.NotNull(marketing?.ClassifiedAt);
        Assert.Equal("No matching tech keyword", marketing?.FilterReason);
        Assert.Null(marketing?.Summary);
        var software = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Software Engineer");
        Assert.Equal(85, software?.MatchScore);
        Assert.NotNull(software?.ClassifiedAt);
        Assert.Null(software?.FilterReason);
        Assert.Equal("Good .NET fit", software?.Summary);
    }

    [Fact]
    public async Task MaxAiCallsTest()
    {
        await using var db = CreateInMemoryDb();
        db.JobPostings.AddRange(new List<JobPosting>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Senior .NET Backend Engineer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "",
                PublishedAt = DateTimeOffset.UtcNow.AddHours(-1)
            },
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Software Engineer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "Experience with C# and PostgreSQL",
                PublishedAt = DateTimeOffset.UtcNow.AddHours(-2)
            },
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Platform Developer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "We run microservices in Docker containers",
                PublishedAt = DateTimeOffset.UtcNow.AddHours(-3)
            }
        });
        
        await db.SaveChangesAsync();

        var filter = new RegexTechJobFilter(Options.Create(new TechJobFilterOptions
            { Keywords = ["C#", ".NET", "Software Engineer", "Backend", "Platform"] }));

        var jobClassifier = new FakeJobClassifier((_) =>  new JobClassification(
            RequiresGerman: false,
            TechStack: ["C#", "PostgreSQL"],
            CloudProvider: "AWS",
            MatchScore: 85,
            MissingSkills: [],
            Summary: "Good .NET fit"));

        var classificationService =
            new JobClassificationService(db, filter, jobClassifier, NullLogger<JobClassificationService>.Instance);
        
        var result = await classificationService.ClassifyPendingAsync(2);
        
        Assert.Equal(2, result.Classified);
        Assert.Equal(0, result.FilteredOut);
        Assert.Equal(0, result.Failed);
        var software = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Platform Developer");
        Assert.Null(software?.ClassifiedAt);
        Assert.Equal(1, await db.JobPostings.CountAsync(j => j.ClassifiedAt == null));
    }

    [Fact]
    public async Task ClassifyFailedTest()
    {
        await using var db = CreateInMemoryDb();
        db.JobPostings.AddRange(new List<JobPosting>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Platform Developer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "We run microservices in Docker containers"
            },
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Software Engineer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "Experience with C# and PostgreSQL"
            }
        });
        
        await db.SaveChangesAsync();

        var filter = new RegexTechJobFilter(Options.Create(new TechJobFilterOptions
            { Keywords = ["C#", ".NET", "Software Engineer", "Platform"] }));
        
        var jobClassifier = new FakeJobClassifier((job) =>
        {
            if (job.Title == "Platform Developer")
            {
                throw new HttpRequestException("Simulated failure");
            }

            return new JobClassification(false, ["C#"], "AWS", 85, [], "Good fit");
        });

        var classificationService =
            new JobClassificationService(db, filter, jobClassifier, NullLogger<JobClassificationService>.Instance);
        
        var result = await classificationService.ClassifyPendingAsync();
        
        Assert.Equal(1, result.Classified);
        Assert.Equal(0, result.FilteredOut);
        Assert.Equal(1, result.Failed);
        var software = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Software Engineer");
        Assert.NotNull(software?.ClassifiedAt);
        var failure = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Platform Developer");
        Assert.Null(failure?.ClassifiedAt);
    }
    
    [Fact]
    public async Task ClassificationFailuresTest()
    {
        await using var db = CreateInMemoryDb();
        
        db.JobPostings.AddRange(new List<JobPosting>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Platform Developer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "We run microservices in Docker containers",
                ClassificationFailures = 3
            },
            new()
            {
                Id = Guid.NewGuid(),
                Source = "Arbeitnow",
                ExternalId = Guid.NewGuid().ToString(),
                Title = "Software Engineer",
                Company = "Test GmbH",
                Location = "Berlin",
                Url = "https://example.com/job",
                Description = "Experience with C# and PostgreSQL",
                ClassificationFailures = 0
            }
        });
        
        await db.SaveChangesAsync();

        var filter = new RegexTechJobFilter(Options.Create(new TechJobFilterOptions
            { Keywords = ["C#", ".NET", "Software Engineer", "Platform"] }));
        
        var jobClassifier = new FakeJobClassifier((job) => throw new HttpRequestException("Simulated failure"));
        
        var classificationService =
            new JobClassificationService(db, filter, jobClassifier, NullLogger<JobClassificationService>.Instance);
        
        var result = await classificationService.ClassifyPendingAsync();
        
        Assert.Equal(0, result.Classified);
        Assert.Equal(0, result.FilteredOut);
        Assert.Equal(1, result.Failed);
        var software = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Software Engineer");
        Assert.Equal(1, software?.ClassificationFailures);
    }

    [Fact]
    public async Task ClassifyPendingAsync_LoadsActiveProfileAndPassesToFilterAndClassifier()
    {
        await using var db = CreateInMemoryDb();
        db.CandidateProfiles.Add(new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Summary = "Rust systems engineer",
            Keywords = ["Rust"],
            ExcludeKeywords = ["Junior"]
        });
        db.JobPostings.Add(new JobPosting
        {
            Id = Guid.NewGuid(),
            Source = "Himalayas",
            ExternalId = "rust-1",
            Title = "Backend Engineer",
            Company = "Systems GmbH",
            Location = "Remote Germany",
            Url = "https://example.com/rust",
            Description = "Writing distributed systems in Rust"
        });
        await db.SaveChangesAsync();

        // Default config only has C#, NOT Rust — proves active DB profile overrides config
        var filter = new RegexTechJobFilter(Options.Create(new TechJobFilterOptions { Keywords = ["C#"] }));

        CandidateProfile? receivedProfile = null;
        var classifier = new CapturingJobClassifier(profile =>
        {
            receivedProfile = profile;
            return new JobClassification(false, ["Rust"], "AWS", 90, [], "Great Rust fit.");
        });

        var service = new JobClassificationService(db, filter, classifier, NullLogger<JobClassificationService>.Instance);
        var result = await service.ClassifyPendingAsync();

        Assert.Equal(1, result.Classified);
        Assert.Equal(0, result.FilteredOut);
        Assert.NotNull(receivedProfile);
        Assert.Equal("Rust systems engineer", receivedProfile!.Summary);
    }

    private sealed class CapturingJobClassifier(Func<CandidateProfile?, JobClassification> responder) : IJobClassifier
    {
        public Task<JobClassification> ClassifyAsync(JobPosting job, CandidateProfile? profile = null, CancellationToken cancellationToken = default)
            => Task.FromResult(responder(profile));
    }
}