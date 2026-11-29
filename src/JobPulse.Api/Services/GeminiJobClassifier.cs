using System.Net.Http.Json;
using System.Text.Json;
using JobPulse.Api.Models;
using Microsoft.Extensions.Options;

namespace JobPulse.Api.Services;

public class GeminiOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-3.5-flash-lite";
}

public class GeminiJobClassifier : IJobClassifier
{
    private readonly HttpClient _httpClient;
    private readonly GeminiOptions _options;
    private readonly ILogger<GeminiJobClassifier> _logger;
    
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public GeminiJobClassifier(HttpClient httpClient, IOptions<GeminiOptions> options,
        ILogger<GeminiJobClassifier> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<JobClassification> ClassifyAsync(JobPosting job, CancellationToken cancellationToken = default)
    {
        var url = $"v1beta/models/{_options.Model}:generateContent";

        var payload = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = BuildPrompt(job) } } }
            },
            generationConfig = new
            {
                responseMimeType = "application/json",
                temperature = 0.1
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("x-goog-api-key", _options.ApiKey);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("Gemini API error {StatusCode}: {Body}", (int)response.StatusCode, errorBody);
            response.EnsureSuccessStatusCode();
        }

        using var doc = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        var jsonText = doc.RootElement
            .GetProperty("candidates")[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString();

        if (string.IsNullOrWhiteSpace(jsonText))
            throw new InvalidOperationException("Gemini returned an empty classification response.");

        var result = JsonSerializer.Deserialize<JobClassification>(jsonText, JsonOptions)
                     ?? throw new InvalidOperationException("Failed to deserialize Gemini classification JSON.");

        _logger.LogInformation("Classified job {JobId} ({Title}): MatchScore={Score}, RequiresGerman={RequiresGerman}",
            job.Id, job.Title, result.MatchScore, result.RequiresGerman);

        return result with { MatchScore = Math.Clamp(result.MatchScore, 0, 100) };
    }
    
    private static string BuildPrompt(JobPosting job)
    {
        var description = job.Description.Length > 4000
            ? job.Description[..4000]
            : job.Description;

        return $$"""
                 You are a technical recruiter evaluating a job posting for a Senior Software Engineer
                 with 7+ years of C#/.NET experience transitioning into Backend/Platform/Cloud engineering in Germany (English-speaking).

                 Return ONLY a JSON object with these exact keys:
                 - "requiresGerman": boolean (true if fluent German is required or job is written primarily in German)
                 - "techStack": array of strings (key languages, frameworks, databases mentioned)
                 - "cloudProvider": string or null ("AWS", "Azure", "GCP", or null if none mentioned)
                 - "matchScore": integer from 0 to 100 (fit for a Senior C#/.NET backend engineer who speaks English, not fluent German)
                 - "missingSkills": array of strings (important skills required by the job outside core C#/.NET/CI-CD)
                 - "summary": 1-2 sentence English summary of the role

                 Job Title: {{job.Title}}
                 Company: {{job.Company}}
                 Location: {{job.Location}} (Remote: {{job.Remote}})
                 Description:
                 {{description}}
                 """;
    }
}