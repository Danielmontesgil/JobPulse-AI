using System.Net;
using System.Text;
using JobPulse.Api.Clients;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobPulse.Tests;

public class RemotiveClientTests
{
    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(responder(request));
    }

    private static RemotiveClient CreateClient(string jsonResponse)
    {
        var httpClient = new HttpClient(new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonResponse, Encoding.UTF8, "application/json")
            }))
        {
            BaseAddress = new Uri("https://remotive.com/")
        };

        return new RemotiveClient(httpClient, NullLogger<RemotiveClient>.Instance);
    }

    [Fact]
    public async Task FetchJobsAsync_ValidResponse_MapsFieldsDeduplicatesAndUsesUtc()
    {
        const string json = """
        {
          "jobs": [
            {
              "id": 12345,
              "url": "https://remotive.com/remote-jobs/software-dev/dotnet-engineer-12345",
              "title": "Mid-level .NET Backend Engineer",
              "company_name": "Acme Remote",
              "publication_date": "2026-07-04T16:53:04",
              "candidate_required_location": "Europe",
              "description": "<p>C# and PostgreSQL</p>"
            },
            {
              "id": 12345,
              "url": "https://remotive.com/remote-jobs/software-dev/dotnet-engineer-12345",
              "title": "Duplicate entry",
              "company_name": "Acme Remote",
              "publication_date": "2026-07-04T16:53:04",
              "candidate_required_location": "Europe",
              "description": "<p>Duplicate</p>"
            }
          ]
        }
        """;

        var client = CreateClient(json);
        var jobs = await client.FetchJobsAsync();

        var job = Assert.Single(jobs);
        Assert.Equal("Remotive", job.Source);
        Assert.Equal("12345", job.ExternalId);
        Assert.Equal("Mid-level .NET Backend Engineer", job.Title);
        Assert.Equal("Acme Remote", job.Company);
        Assert.Equal("Europe", job.Location);
        Assert.True(job.Remote);
        Assert.NotNull(job.PublishedAt);
        Assert.Equal(TimeSpan.Zero, job.PublishedAt.Value.Offset);
        Assert.Equal(new DateTimeOffset(2026, 7, 4, 16, 53, 4, TimeSpan.Zero), job.PublishedAt.Value);
    }

    [Fact]
    public async Task FetchJobsAsync_InvalidPublicationDate_SetsPublishedAtNull()
    {
        const string json = """
        {
          "jobs": [
            {
              "id": 99,
              "url": "https://remotive.com/remote-jobs/software-dev/job-99",
              "title": "Unity Tools Engineer",
              "company_name": "Studio",
              "publication_date": "",
              "candidate_required_location": "Worldwide",
              "description": "Unity and C#"
            }
          ]
        }
        """;

        var client = CreateClient(json);
        var jobs = await client.FetchJobsAsync();

        var job = Assert.Single(jobs);
        Assert.Null(job.PublishedAt);
    }
}
