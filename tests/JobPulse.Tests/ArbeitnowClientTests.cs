using System.Net;
using System.Text;
using JobPulse.Api.Clients;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobPulse.Tests;

public class ArbeitnowClientTests
{
    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(responder(request));
    }

    private static ArbeitnowClient CreateClient(string jsonResponse)
    {
        var httpClient = new HttpClient(new FakeHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonResponse, Encoding.UTF8, "application/json")
            }))
        {
            BaseAddress = new Uri("https://www.arbeitnow.com/")
        };

        return new ArbeitnowClient(httpClient, NullLogger<ArbeitnowClient>.Instance);
    }

    [Fact]
    public async Task FetchJobsAsync_ValidResponse_MapsFieldsDeduplicatesAndConvertsUnixTimestamp()
    {
        const string json = """
        {
          "data": [
            {
              "slug": "dotnet-backend-berlin-1",
              "company_name": "Berlin GmbH",
              "title": ".NET Backend Engineer",
              "description": "C# and Docker",
              "remote": true,
              "url": "https://www.arbeitnow.com/jobs/dotnet-backend-berlin-1",
              "location": "Berlin",
              "created_at": 1751647984
            },
            {
              "slug": "dotnet-backend-berlin-1",
              "company_name": "Berlin GmbH",
              "title": "Duplicate",
              "description": "Duplicate",
              "remote": true,
              "url": "https://www.arbeitnow.com/jobs/dotnet-backend-berlin-1",
              "location": "Berlin",
              "created_at": 1751647984
            }
          ]
        }
        """;

        var client = CreateClient(json);
        var jobs = await client.FetchJobsAsync();

        var job = Assert.Single(jobs);
        Assert.Equal("Arbeitnow", job.Source);
        Assert.Equal("dotnet-backend-berlin-1", job.ExternalId);
        Assert.Equal(".NET Backend Engineer", job.Title);
        Assert.Equal("Berlin GmbH", job.Company);
        Assert.Equal("Berlin", job.Location);
        Assert.True(job.Remote);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1751647984), job.PublishedAt);
        Assert.Equal(TimeSpan.Zero, job.PublishedAt!.Value.Offset);
    }

    [Fact]
    public async Task FetchJobsAsync_EmptyData_ReturnsEmptyList()
    {
        const string json = """{ "data": [] }""";

        var client = CreateClient(json);
        var jobs = await client.FetchJobsAsync();

        Assert.Empty(jobs);
    }
}
