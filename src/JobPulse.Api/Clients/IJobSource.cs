using JobPulse.Api.Models;

namespace JobPulse.Api.Clients;

public interface IJobSource
{
    public string SourceName { get; }
    public Task<IReadOnlyList<JobPosting>> FetchJobsAsync(
        CandidateProfile? profile = null,
        CancellationToken cancellationToken = default);
}