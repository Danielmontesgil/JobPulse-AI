using System.Net;
using System.Text;
using System.Text.Json;
using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobPulse.Tests;

public class GeminiJobClassifierTests
{
    private static readonly JobPosting SampleJob = new()
    {
        Id = Guid.NewGuid(),
        Source = "Arbeitnow",
        ExternalId = "senior-dotnet-berlin",
        Title = "Senior .NET Backend Engineer",
        Company = "Tech GmbH",
        Location = "Berlin",
        Remote = true,
        Url = "https://example.com/job",
        Description = "Build cloud-native APIs with C#, .NET 9, PostgreSQL, Docker, and AWS. English-speaking team."
    };

    private static GeminiJobClassifier CreateClassifier(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var httpClient = new HttpClient(new FakeHttpMessageHandler(responder))
        {
            BaseAddress = new Uri("https://generativelanguage.googleapis.com/")
        };
        var options = Options.Create(new GeminiOptions { ApiKey = "test-key", Model = "gemini-3.5-flash-lite" });
        return new GeminiJobClassifier(httpClient, options, NullLogger<GeminiJobClassifier>.Instance);
    }

    private static HttpResponseMessage GeminiOkResponse(object classificationPayload)
    {
        var innerJson = JsonSerializer.Serialize(classificationPayload);
        var geminiEnvelope = JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new { content = new { parts = new[] { new { text = innerJson } } } }
            }
        });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(geminiEnvelope, Encoding.UTF8, "application/json")
        };
    }

    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(responder(request));
    }

    [Fact]
    public async Task ClassifyAsync_ValidResponse_ParsesFieldsAndSendsApiKeyHeader()
    {
        string? capturedApiKey = null;
        var classifier = CreateClassifier(request =>
        {
            capturedApiKey = request.Headers.GetValues("x-goog-api-key").FirstOrDefault();
            return GeminiOkResponse(new
            {
                requiresGerman = false, techStack = new[] { "C#", ".NET", "PostgreSQL" }, cloudProvider = "AWS",
                matchScore = 92, missingSkills = new[] { "Terraform" }, summary = "Great backend fit."
            });
        });
        var result = await classifier.ClassifyAsync(SampleJob);
        
        Assert.Equal("test-key", capturedApiKey);
        Assert.False(result.RequiresGerman);
        Assert.Equal(new[] { "C#", ".NET", "PostgreSQL" }, result.TechStack);
        Assert.Equal("AWS", result.CloudProvider);
        Assert.Equal(92, result.MatchScore);
        Assert.Equal(new[] { "Terraform" }, result.MissingSkills);
        Assert.Equal("Great backend fit.", result.Summary);
    }

    [Fact]
    public async Task ClassifyAsync_MatchScoreAbove100_ClampsTo100()
    {
        var classifier = CreateClassifier(request =>
        {
            return GeminiOkResponse(new
            {
                requiresGerman = false, techStack = new[] { "C#", ".NET", "PostgreSQL" }, cloudProvider = "AWS",
                matchScore = 150
                , missingSkills = new[] { "Terraform" }, summary = "Great backend fit."
            });
        });
        
        var result = await classifier.ClassifyAsync(SampleJob);

        Assert.Equal(100, result.MatchScore);
    }
    
    [Fact]
    public async Task ClassifyAsync_ServiceUnavailable_ThrowsHttpRequestException()
    {
        var classifier = CreateClassifier(request => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        await Assert.ThrowsAsync<HttpRequestException>(() => classifier.ClassifyAsync(SampleJob));
    }

    [Fact]
    public async Task ClassifyAsync_WithCandidateProfile_SendsDynamicSystemInstruction()
    {
        string? capturedBody = null;
        var classifier = CreateClassifier(request =>
        {
            capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return GeminiOkResponse(new
            {
                requiresGerman = false, techStack = new[] { "Rust" }, cloudProvider = "AWS",
                matchScore = 88, missingSkills = Array.Empty<string>(), summary = "Strong Rust match."
            });
        });

        var profile = new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Summary = "Mid-level Rust systems engineer.",
            TargetRoles = ["Backend Engineer", "Systems Engineer"],
            TargetSeniority = "Mid-level (exclude Junior/Intern)",
            PreferredLocations = "Remote Germany",
            Languages = "English (fluent)",
            Keywords = ["Rust", "PostgreSQL", "Docker"]
        };

        await classifier.ClassifyAsync(SampleJob, profile);

        Assert.NotNull(capturedBody);
        Assert.Contains("Mid-level Rust systems engineer.", capturedBody);
        Assert.Contains("Mid-level (exclude Junior/Intern)", capturedBody);
        Assert.Contains("Rust, PostgreSQL, Docker", capturedBody);
    }
}