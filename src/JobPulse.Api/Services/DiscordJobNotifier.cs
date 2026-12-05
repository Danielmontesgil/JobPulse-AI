using JobPulse.Api.Models;
using Microsoft.Extensions.Options;

namespace JobPulse.Api.Services;

public class NotifierOptions
{
    public string WebhookUrl { get; set; } = string.Empty;
    public int MinMatchScore { get; set; } = 70;
}

public class DiscordJobNotifier : IJobNotifier
{
    private readonly HttpClient _httpClient;
    private readonly NotifierOptions _options;
    private readonly ILogger<DiscordJobNotifier> _logger;

    public DiscordJobNotifier(HttpClient httpClient, IOptions<NotifierOptions> options, ILogger<DiscordJobNotifier> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<bool> NotifyAsync(JobPosting job, CancellationToken cancellationToken =  default)
    {
        if (string.IsNullOrWhiteSpace(_options.WebhookUrl))
        {
            _logger.LogWarning("No WebhookUrl set for DiscordJobNotifier");
            return false;
        }

        var message = $"""
                       **[{job.MatchScore}/100] {job.Title}** — {job.Company}
                       Location: {job.Location} (Remote: {job.Remote})
                       Summary: {job.Summary}
                       Url: {job.Url}
                       """;

        var payload = new { content = message };

        using var response = await _httpClient.PostAsJsonAsync(_options.WebhookUrl, payload, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Discord Notifier error {StatusCode}: {Body}", (int)response.StatusCode, errorBody);
            response.EnsureSuccessStatusCode();
        }
        
        return true;
    }
}