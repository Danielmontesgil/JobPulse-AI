using System.Net;
using System.Text;
using System.Text.Json;
using JobPulse.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobPulse.Tests;

public class GeminiProfileExtractorTests
{
    private static GeminiProfileExtractor CreateExtractor(
        Func<HttpRequestMessage, HttpResponseMessage> responder,
        string apiKey = "test-key")
    {
        var httpClient = new HttpClient(new FakeHttpMessageHandler(responder))
        {
            BaseAddress = new Uri("https://generativelanguage.googleapis.com/")
        };
        var options = Options.Create(new GeminiOptions { ApiKey = apiKey, Model = "gemini-3.5-flash-lite" });
        return new GeminiProfileExtractor(httpClient, options, NullLogger<GeminiProfileExtractor>.Instance);
    }

    private static HttpResponseMessage GeminiOkResponse(object payload)
    {
        var innerJson = JsonSerializer.Serialize(payload);
        var envelope = JsonSerializer.Serialize(new
        {
            candidates = new[]
            {
                new { content = new { parts = new[] { new { text = innerJson } } } }
            }
        });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(envelope, Encoding.UTF8, "application/json")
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
    public async Task ExtractFromCvTextAsync_ValidResponse_ParsesAndNormalizesFields()
    {
        string? capturedApiKey = null;
        var extractor = CreateExtractor(request =>
        {
            capturedApiKey = request.Headers.GetValues("x-goog-api-key").FirstOrDefault();
            return GeminiOkResponse(new
            {
                summary = "  C# / .NET backend engineer with Unity tools background.  ",
                targetRoles = new[] { "Backend Engineer", "backend engineer", " ", "Software Engineer" },
                targetSeniority = "  Mid-level (exclude Junior/Intern)  ",
                preferredLocations = "  Remote Germany / Freiburg  ",
                languages = "  English (fluent), Spanish (native)  ",
                keywords = new[] { "C#", ".NET", "c#", "PostgreSQL", "Docker" },
                excludeKeywords = new[] { "Werkstudent", "Praktikum", "Junior", "junior" }
            });
        });

        var result = await extractor.ExtractFromCvTextAsync("Sample CV text with C# and .NET experience.");

        Assert.Equal("test-key", capturedApiKey);
        Assert.Equal("C# / .NET backend engineer with Unity tools background.", result.Summary);
        Assert.Equal(new[] { "Backend Engineer", "Software Engineer" }, result.TargetRoles);
        Assert.Equal("Mid-level (exclude Junior/Intern)", result.TargetSeniority);
        Assert.Equal("Remote Germany / Freiburg", result.PreferredLocations);
        Assert.Equal("English (fluent), Spanish (native)", result.Languages);
        Assert.Equal(new[] { "C#", ".NET", "PostgreSQL", "Docker" }, result.Keywords);
        Assert.Equal(new[] { "Werkstudent", "Praktikum", "Junior" }, result.ExcludeKeywords);
    }

    [Fact]
    public async Task ExtractFromCvTextAsync_EmptyApiKey_ThrowsInvalidOperationException()
    {
        var extractor = CreateExtractor(_ => new HttpResponseMessage(HttpStatusCode.OK), apiKey: "");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            extractor.ExtractFromCvTextAsync("Sample CV text"));
    }

    [Fact]
    public async Task ExtractFromCvTextAsync_EmptyCvText_ThrowsArgumentException()
    {
        var extractor = CreateExtractor(_ => new HttpResponseMessage(HttpStatusCode.OK));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            extractor.ExtractFromCvTextAsync("   "));
    }

    [Fact]
    public async Task ExtractFromCvTextAsync_ServiceUnavailable_ThrowsHttpRequestException()
    {
        var extractor = CreateExtractor(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            extractor.ExtractFromCvTextAsync("Sample CV text"));
    }
}
