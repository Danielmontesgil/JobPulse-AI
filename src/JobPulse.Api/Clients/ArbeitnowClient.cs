using JobPulse.Api.Models;

namespace JobPulse.Api.Clients;

public class ArbeitnowClient : IJobSource
{
    public string SourceName => "Arbeitnow";
    private readonly HttpClient _httpClient;
    private readonly ILogger<ArbeitnowClient> _logger;

    public ArbeitnowClient(HttpClient httpClient, ILogger<ArbeitnowClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }
    
    public async Task<IReadOnlyList<JobPosting>> FetchJobsAsync(
        CandidateProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetFromJsonAsync<ArbeitnowResponse>("api/job-board-api", cancellationToken);
        var jobs = response?.Data ?? [];
        _logger.LogInformation("Fetched {Count} jobs from Arbeitnow", jobs.Count);
        
        return jobs.DistinctBy(j => j.Slug)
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
    }
}