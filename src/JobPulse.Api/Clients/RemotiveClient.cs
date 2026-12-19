using System.Globalization;
using JobPulse.Api.Models;

namespace JobPulse.Api.Clients;

public class RemotiveClient : IJobSource
{
    public string SourceName => "Remotive";
    private readonly HttpClient _httpClient;
    private readonly ILogger<RemotiveClient> _logger;

    public RemotiveClient(HttpClient httpClient, ILogger<RemotiveClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }
    public async Task<IReadOnlyList<JobPosting>> FetchJobsAsync(
        CandidateProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetFromJsonAsync<RemotiveResponse>("api/remote-jobs?category=software-dev", cancellationToken);
        var jobs = response?.Jobs ?? [];
        _logger.LogInformation("Fetched {Count} jobs from Remotive", jobs.Count);
        
        return jobs.DistinctBy(j => j.Id)
            .Select(j => new JobPosting
            {
                Id = Guid.NewGuid(),
                Source = SourceName,
                ExternalId = j.Id.ToString(),
                Title = j.Title,
                Company = j.CompanyName,
                Location = j.Location,
                Remote = true,
                Url = j.Url,
                Description = j.Description,
                PublishedAt = DateTimeOffset.TryParse(j.CreatedAt, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed) ? parsed : null,
                IngestedAt = DateTimeOffset.UtcNow
            })
            .ToList();
    }
}