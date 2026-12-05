using JobPulse.Api.Data;
using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobPulse.Tests;

public class JobNotificationServiceTests
{
    private sealed class FakeJobNotifier : IJobNotifier
    {
        private readonly Func<JobPosting, bool> _responder;
        public FakeJobNotifier(Func<JobPosting, bool> responder)
        {
            _responder = responder;
        }
        
        public Task<bool> NotifyAsync(JobPosting job, CancellationToken cancellationToken = default)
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
    public async Task NotifyFiltersCorrectly()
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
                Description = "Planung von Events und Marketing",
                RequiresGerman = false,
                MatchScore = 20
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
                RequiresGerman = false,
                MatchScore = 90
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
                RequiresGerman = true,
                MatchScore = 80
            }
        });
        
        await db.SaveChangesAsync();

        var notifier = new FakeJobNotifier((_) => true);
        
        var notificationService = new JobNotificationService(db, notifier, 
            Options.Create(new NotifierOptions { MinMatchScore = 70 }), NullLogger<JobNotificationService>.Instance);

        var response1 = await notificationService.NotifyAsync();
        Assert.Equal(1, response1.Notified);
        Assert.Equal(0, response1.Failed);
        var jobPosting = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Software Engineer");
        Assert.NotNull(jobPosting?.NotifiedAt);
        jobPosting = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Platform Developer");
        Assert.Null(jobPosting?.NotifiedAt);
        jobPosting = await db.JobPostings.FirstOrDefaultAsync(j => j.Title == "Praktikum Eventmanagement");
        Assert.Null(jobPosting?.NotifiedAt);
        var response2 = await notificationService.NotifyAsync();
        Assert.Equal(0, response2.Notified);
        Assert.Equal(0, response2.Failed);
    }
}