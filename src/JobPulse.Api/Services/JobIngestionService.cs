using JobPulse.Api.Clients;
using JobPulse.Api.Data;
using JobPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace JobPulse.Api.Services;

public record IngestionResult(int Fetched, int Inserted, int Skipped);

public class JobIngestionService
{
    private readonly IEnumerable<IJobSource> _jobSources;
    private readonly JobPulseDbContext _db;
    private readonly ILogger<JobIngestionService> _logger;
    
    public JobIngestionService(IEnumerable<IJobSource> jobSources, JobPulseDbContext jobPulseDbContext,
        ILogger<JobIngestionService> logger)
    {
        _jobSources = jobSources;
        _db = jobPulseDbContext;
        _logger = logger;
    }

    public async Task<IngestionResult> IngestJobSourcesAsync(CancellationToken cancellationToken = default)
    {
        var activeProfile = await _db.CandidateProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == CandidateProfile.ActiveProfileId, cancellationToken);

        var remoteTotal = 0;
        var newPostingTotal = 0;
        var skipped = 0;
        foreach (var jobSource in _jobSources)
        {
            try
            {
                var remoteJobs = await jobSource.FetchJobsAsync(activeProfile, cancellationToken);
                
                var remoteIds = remoteJobs.Select(j => j.ExternalId).Distinct().ToList();

                var existingIds = await _db.JobPostings
                    .Where(j => j.Source == jobSource.SourceName && remoteIds.Contains(j.ExternalId))
                    .Select(j => j.ExternalId)
                    .ToHashSetAsync(cancellationToken);

                var newPostings = remoteJobs
                    .Where(j => !existingIds.Contains(j.ExternalId))
                    .DistinctBy(j => j.ExternalId)
                    .ToList();

                if (newPostings.Count > 0)
                {
                    _db.JobPostings.AddRange(newPostings);
                    await _db.SaveChangesAsync(cancellationToken);
                }

                skipped += remoteJobs.Count - newPostings.Count;
                remoteTotal += remoteJobs.Count;
                newPostingTotal += newPostings.Count;
                _logger.LogInformation("Ingested {SourceName} jobs: Fetched={Fetched}, Inserted={Inserted}, Skipped={Skipped}",
                    jobSource.SourceName, remoteJobs.Count, newPostings.Count, remoteJobs.Count - newPostings.Count);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Ingested jobs failed in Source: {SourceName}", jobSource.SourceName);
            }
            
        }

        return new IngestionResult(remoteTotal, newPostingTotal, skipped);
    }
}