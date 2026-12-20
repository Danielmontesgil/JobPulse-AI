using System.Globalization;
using System.Net;
using JobPulse.Api.Models;

namespace JobPulse.Api.Clients;

public class JobicyClient : IJobSource
{
    public string SourceName => "Jobicy";
    private readonly HttpClient _httpClient;
    private readonly ILogger<JobicyClient> _logger;

    public JobicyClient(HttpClient httpClient, ILogger<JobicyClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<JobPosting>> FetchJobsAsync(
        CandidateProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetFromJsonAsync<JobicyResponse>(
            "api/jobs?count=50&geo=europe&industry=dev",
            cancellationToken);

        var jobs = response?.Jobs ?? [];
        _logger.LogInformation("Fetched {Count} jobs from Jobicy", jobs.Count);

        return jobs.DistinctBy(j => j.Id)
            .Select(j => new JobPosting
            {
                Id = Guid.NewGuid(),
                Source = SourceName,
                ExternalId = j.Id.ToString(CultureInfo.InvariantCulture),
                Title = WebUtility.HtmlDecode(j.JobTitle),
                Company = WebUtility.HtmlDecode(j.CompanyName),
                Location = string.IsNullOrWhiteSpace(j.JobGeo) ? "Europe" : WebUtility.HtmlDecode(j.JobGeo),
                Remote = true,
                Url = j.Url,
                Description = j.JobDescription,
                PublishedAt = DateTimeOffset.TryParse(
                    j.PubDate,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var parsed) ? parsed : null,
                IngestedAt = DateTimeOffset.UtcNow
            })
            .ToList();
    }
}
