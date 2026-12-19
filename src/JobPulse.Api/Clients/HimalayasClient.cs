using JobPulse.Api.Models;

namespace JobPulse.Api.Clients;

public class HimalayasClient : IJobSource
{
    private const int MaxSearchQueries = 5;
    private static readonly string[] DefaultSearchQueries = ["C#", ".NET", "Unity"];

    public string SourceName => "Himalayas";
    private readonly HttpClient _httpClient;
    private readonly ILogger<HimalayasClient> _logger;

    public HimalayasClient(HttpClient httpClient, ILogger<HimalayasClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<JobPosting>> FetchJobsAsync(
        CandidateProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        var searchQueries = ResolveSearchQueries(profile);
        var jobs = new List<HimalayasJob>();

        foreach (var searchQuery in searchQueries)
        {
            var requestUri = "jobs/api/search?country=Germany&q=" + Uri.EscapeDataString(searchQuery);
            var response = await _httpClient.GetFromJsonAsync<HimalayasResponse>(requestUri, cancellationToken);
            var queryJobs = response?.Jobs ?? [];
            jobs.AddRange(queryJobs);
            _logger.LogInformation("Fetched {Count} jobs from Himalayas for query {Query}", queryJobs.Count, searchQuery);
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

    private static IReadOnlyList<string> ResolveSearchQueries(CandidateProfile? profile)
    {
        if (profile is null || profile.Keywords.Count == 0)
        {
            return DefaultSearchQueries;
        }

        var queries = profile.Keywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxSearchQueries)
            .ToList();

        return queries.Count > 0 ? queries : DefaultSearchQueries;
    }
}
