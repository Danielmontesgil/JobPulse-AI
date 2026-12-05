using JobPulse.Api.Models;

namespace JobPulse.Api.Services;

public interface IJobNotifier
{
    Task<bool> NotifyAsync(JobPosting job, CancellationToken cancellationToken = default);
}