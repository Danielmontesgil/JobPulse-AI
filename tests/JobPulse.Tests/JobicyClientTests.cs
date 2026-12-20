using System.Net;
using System.Text;
using JobPulse.Api.Clients;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobPulse.Tests;

public class JobicyClientTests
{
    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(responder(request));
    }

    private static JobicyClient CreateClient(Func<HttpRequestMessage, string> jsonResponder)
    {
        var httpClient = new HttpClient(new FakeHttpMessageHandler(req =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonResponder(req), Encoding.UTF8, "application/json")
            }))
        {
            BaseAddress = new Uri("https://jobicy.com/")
        };

        return new JobicyClient(httpClient, NullLogger<JobicyClient>.Instance);
    }

    [Fact]
    public async Task FetchJobsAsync_ValidResponse_MapsFieldsDecodesEntitiesAndDeduplicates()
    {
        string? capturedPath = null;
        var client = CreateClient(req =>
        {
            capturedPath = req.RequestUri!.PathAndQuery;
            return """
            {
              "jobs": [
                {
                  "id": 163264,
                  "url": "https://jobicy.com/jobs/163264-backend-dotnet",
                  "jobTitle": "C# &amp; .NET Backend Engineer",
                  "companyName": "Acme &amp; Co",
                  "jobGeo": "Germany",
                  "jobDescription": "<p>Build APIs in C# and PostgreSQL.</p>",
                  "pubDate": "2026-12-20T02:48:34+00:00"
                },
                {
                  "id": 163264,
                  "url": "https://jobicy.com/jobs/163264-backend-dotnet",
                  "jobTitle": "Duplicate entry",
                  "companyName": "Acme",
                  "jobGeo": "Germany",
                  "jobDescription": "<p>Duplicate</p>",
                  "pubDate": "2026-12-20T02:48:34+00:00"
                },
                {
                  "id": 163265,
                  "url": "https://jobicy.com/jobs/163265-unity-tools",
                  "jobTitle": "Unity Tools Developer",
                  "companyName": "Studio GmbH",
                  "jobGeo": "",
                  "jobDescription": "<p>Unity C# tooling</p>",
                  "pubDate": "not-a-date"
                }
              ]
            }
            """;
        });

        var jobs = await client.FetchJobsAsync();

        Assert.Equal("/api/jobs?count=50&geo=europe&industry=dev", capturedPath);
        Assert.Equal(2, jobs.Count);

        var first = Assert.Single(jobs, j => j.ExternalId == "163264");
        Assert.Equal("Jobicy", first.Source);
        Assert.Equal("C# & .NET Backend Engineer", first.Title);
        Assert.Equal("Acme & Co", first.Company);
        Assert.Equal("Germany", first.Location);
        Assert.True(first.Remote);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 2, 48, 34, TimeSpan.Zero), first.PublishedAt);

        var second = Assert.Single(jobs, j => j.ExternalId == "163265");
        Assert.Equal("Europe", second.Location);
        Assert.Null(second.PublishedAt);
    }
}
