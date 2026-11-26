using JobPulse.Api.Clients;
using JobPulse.Api.Data;
using JobPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace JobPulse.Api.Services;

public record IngestionResult(int Fetched, int Inserted, int Skipped);

public class JobIngestionService
{
    private const string SourceName = "Arbeitnow";
    private readonly ArbeitnowClient _arbeitnowClient;
    private readonly JobPulseDbContext _db;
    private readonly ILogger<JobIngestionService> _logger;
    
    public JobIngestionService(ArbeitnowClient arbeitnowClient, JobPulseDbContext jobPulseDbContext,
        ILogger<JobIngestionService> logger)
    {
        _arbeitnowClient = arbeitnowClient;
        _db = jobPulseDbContext;
        _logger = logger;
    }

    public async Task<IngestionResult> IngestArbeitnowAsync(CancellationToken cancellationToken = default)
    {
        var remoteJobs = await _arbeitnowClient.FetchJobsAsync(cancellationToken);
        
        var existingIds = await _db.JobPostings
            .Where(j => j.Source == SourceName)
            .Select(j => j.ExternalId)
            .ToHashSetAsync(cancellationToken);
        
        var newPostings = remoteJobs
            .Where(j => !existingIds.Contains(j.Slug))
            .DistinctBy(j => j.Slug)
            .Select(j => new JobPosting
            {
                Id = Guid.NewGuid(),
                Source = SourceName,
                ExternalId = j.Slug,
                Title = j.Title,
                Company = j.CompanyName,
                Location = j.Location,
                Remote = j.Remote,
                Url = j.Url,
                Description = j.Description,
                PublishedAt = DateTimeOffset.FromUnixTimeSeconds(j.CreatedAt),
                IngestedAt = DateTimeOffset.UtcNow
            })
            .ToList();
        
        if (newPostings.Count > 0)
        {
            _db.JobPostings.AddRange(newPostings);
            await _db.SaveChangesAsync(cancellationToken);
        }
        
        var skipped = remoteJobs.Count - newPostings.Count;
        _logger.LogInformation("Ingested Arbeitnow jobs: Fetched={Fetched}, Inserted={Inserted}, Skipped={Skipped}",
            remoteJobs.Count, newPostings.Count, skipped);

        return new IngestionResult(remoteJobs.Count, newPostings.Count, skipped);
    }
}