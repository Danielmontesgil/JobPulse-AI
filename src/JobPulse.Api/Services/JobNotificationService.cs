using JobPulse.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JobPulse.Api.Services;

public record BatchNotificationResult(int Notified, int Failed);

public class JobNotificationService
{
    private readonly JobPulseDbContext _dbContext;
    private readonly IJobNotifier _jobNotifier;
    private readonly NotifierOptions _options;
    private readonly ILogger<JobNotificationService> _logger;
    
    public JobNotificationService(JobPulseDbContext dbContext, IJobNotifier jobNotifier, IOptions<NotifierOptions> options, ILogger<JobNotificationService> logger)
    {
        _dbContext = dbContext;
        _jobNotifier = jobNotifier;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<BatchNotificationResult> NotifyAsync(CancellationToken ct = default)
    {
        var notified = 0;
        var failed = 0;
        
        var toNotify = await _dbContext.JobPostings
            .Where(j => j.MatchScore >= _options.MinMatchScore && j.NotifiedAt == null && j.RequiresGerman == false)
            .OrderByDescending(j=>j.ClassifiedAt)
            .ToListAsync(ct);

        foreach (var jobPosting in toNotify)
        {
            try
            {
                var result = await _jobNotifier.NotifyAsync(jobPosting, ct);

                if (!result)
                {
                    continue;
                }
                notified++;
                jobPosting.NotifiedAt = DateTimeOffset.UtcNow;
                await _dbContext.SaveChangesAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                failed++;
                _logger.LogError(e, "Failed to notify job {JobId} ({Title})", jobPosting.Id, jobPosting.Title);
            }
        }
        
        _logger.LogInformation("Notified Jobs: Notified={Notified}, Failed={Failed}", notified, failed);
        
        return new BatchNotificationResult(notified, failed);
    }
}