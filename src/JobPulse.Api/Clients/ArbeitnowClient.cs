namespace JobPulse.Api.Clients;

public class ArbeitnowClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<ArbeitnowClient> _logger;

    public ArbeitnowClient(HttpClient httpClient, ILogger<ArbeitnowClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ArbeitnowJob>> FetchJobsAsync(
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetFromJsonAsync<ArbeitnowResponse>("api/job-board-api", cancellationToken);
        var jobs = response?.Data ?? [];
        _logger.LogInformation("Fetched {Count} jobs from Arbeitnow", jobs.Count);
        return jobs;
    }
}