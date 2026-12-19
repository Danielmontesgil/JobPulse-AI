using System.Text.RegularExpressions;
using JobPulse.Api.Data;
using JobPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace JobPulse.Api.Services;

public record BatchClassificationResult(int FilteredOut, int Classified, int Failed);

public class JobClassificationService
{
    private readonly JobPulseDbContext _dbContext;
    private readonly IJobFilter _filter;
    private readonly IJobClassifier _jobClassifier;
    private readonly ILogger<JobClassificationService> _logger;

    public JobClassificationService(JobPulseDbContext db, IJobFilter filter, IJobClassifier classifier,
        ILogger<JobClassificationService> logger)
    {
        _dbContext = db;
        _filter = filter;
        _jobClassifier = classifier;
        _logger = logger;
    }

    public async Task<BatchClassificationResult> ClassifyPendingAsync(int maxAiCalls = 5, CancellationToken ct = default)
    {
        var filteredOut = 0;
        var failed = 0;
        var classified = 0;

        var activeProfile = await _dbContext.CandidateProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == CandidateProfile.ActiveProfileId, ct);

        var toClassify = await _dbContext.JobPostings
            .Where(j => j.ClassifiedAt == null && j.ClassificationFailures < 3)
            .OrderByDescending(j => j.PublishedAt)
            .Take(500)
            .ToListAsync(ct);

        foreach (var jobPosting in toClassify)
        {
            JobFilterResult filterResult;
            try
            {
                filterResult = _filter.Evaluate(jobPosting, activeProfile);
            }
            catch (RegexMatchTimeoutException ex)
            {
                failed++;
                jobPosting.ClassificationFailures++;
                _logger.LogWarning(ex, "Regex pre-filter timed out for job {JobId} ({Title})", jobPosting.Id, jobPosting.Title);
                continue;
            }

            if (!filterResult.IsMatch)
            {
                jobPosting.ClassifiedAt = DateTimeOffset.UtcNow;
                jobPosting.MatchScore = 0;
                jobPosting.FilterReason = filterResult.Reason ?? "Filtered out";
                filteredOut++;
            }
            else
            {
                if (classified + failed >= maxAiCalls)
                {
                    continue;
                }

                try
                {
                    var classification = await _jobClassifier.ClassifyAsync(jobPosting, activeProfile, ct);
                    jobPosting.RequiresGerman = classification.RequiresGerman;
                    jobPosting.TechStack = classification.TechStack;
                    jobPosting.CloudProvider = classification.CloudProvider;
                    jobPosting.MatchScore = classification.MatchScore;
                    jobPosting.MissingSkills = classification.MissingSkills;
                    jobPosting.Summary = classification.Summary;
                    jobPosting.FilterReason = null;
                    jobPosting.ClassifiedAt = DateTimeOffset.UtcNow;
                    classified++;

                    await _dbContext.SaveChangesAsync(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception e)
                {
                    failed++;
                    jobPosting.ClassificationFailures++;
                    _logger.LogError(e, "Failed to classify job {JobId} ({Title})", jobPosting.Id, jobPosting.Title);
                }
            }
        }

        await _dbContext.SaveChangesAsync(ct);

        _logger.LogInformation("Classified Jobs: FilteredOut={FilteredOut}, Classified={Classified}, Failed={Failed}",
            filteredOut, classified, failed);

        return new BatchClassificationResult(filteredOut, classified, failed);
    }
}
