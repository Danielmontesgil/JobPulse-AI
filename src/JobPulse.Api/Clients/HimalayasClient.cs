using JobPulse.Api.Models;

namespace JobPulse.Api.Clients;

public class HimalayasClient : IJobSource
{
    private static readonly string[] SearchQueries = ["C#", ".NET", "Unity"]; 
    public string SourceName => "Himalayas";
    private readonly HttpClient _httpClient;
    private readonly ILogger<HimalayasClient> _logger;

    public HimalayasClient(HttpClient httpClient, ILogger<HimalayasClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<JobPosting>> FetchJobsAsync(CancellationToken cancellationToken = default)
    {
        var jobs = new List<HimalayasJob>();
        foreach (var searchQuery in SearchQueries)
        {
            var requestUri = "jobs/api/search?country=Germany&q=" + Uri.EscapeDataString(searchQuery);
            var response = await _httpClient.GetFromJsonAsync<HimalayasResponse>(requestUri, cancellationToken);
            jobs.AddRange(response?.Jobs ?? []);
            _logger.LogInformation("Fetched {Count} jobs from Himalayas", jobs.Count);
        }
        
        return jobs.DistinctBy(j => j.Id)
            .Select(j => new JobPosting
            {
                Id = Guid.NewGuid(),
                Source = SourceName,
                ExternalId = j.Id,
                Title = j.Title,
                Company = j.CompanyName,
                Location = j.Location is null || j.Location.Count == 0 ? "Worldwide" :
                    j.Location.Count <= 3 ? string.Join(", ", j.Location) : "Europe / International",
                Remote = true,
                Url = j.Url,
                Description = j.Description,
                PublishedAt = DateTimeOffset.FromUnixTimeSeconds(j.CreatedAt),
                IngestedAt = DateTimeOffset.UtcNow
            })
            .ToList();
    }
}