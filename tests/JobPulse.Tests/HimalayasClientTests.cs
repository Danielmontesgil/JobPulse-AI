using System.Net;
using System.Text;
using JobPulse.Api.Clients;
using JobPulse.Api.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobPulse.Tests;

public class HimalayasClientTests
{
    private sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => Task.FromResult(responder(request));
    }

    private static HimalayasClient CreateClient(Func<HttpRequestMessage, string> jsonResponder)
    {
        var httpClient = new HttpClient(new FakeHttpMessageHandler(req =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(jsonResponder(req), Encoding.UTF8, "application/json")
            }))
        {
            BaseAddress = new Uri("https://himalayas.app/")
        };

        return new HimalayasClient(httpClient, NullLogger<HimalayasClient>.Instance);
    }

    [Fact]
    public async Task FetchJobsAsync_MultipleQueries_EscapesParamsDeduplicatesAndMapsLocations()
    {
        var requestedUris = new List<string>();

        var client = CreateClient(req =>
        {
            var uri = req.RequestUri!.PathAndQuery;
            requestedUris.Add(uri);

            if (uri.Contains("q=C%23"))
            {
                return """
                {
                  "jobs": [
                    {
                      "guid": "https://himalayas.app/companies/acme/jobs/dotnet-1",
                      "title": "Mid-level C# Backend Engineer",
                      "companyName": "Acme GmbH",
                      "description": "<p>C# and PostgreSQL</p>",
                      "applicationLink": "https://himalayas.app/companies/acme/jobs/dotnet-1?utm_source=api",
                      "locationRestrictions": ["Germany"],
                      "pubDate": 1796475603
                    }
                  ]
                }
                """;
            }

            if (uri.Contains("q=.NET"))
            {
                return """
                {
                  "jobs": [
                    {
                      "guid": "https://himalayas.app/companies/acme/jobs/dotnet-1",
                      "title": "Duplicate across queries",
                      "companyName": "Acme GmbH",
                      "description": "<p>Duplicate</p>",
                      "applicationLink": "https://himalayas.app/companies/acme/jobs/dotnet-1?utm_source=api",
                      "locationRestrictions": ["Germany"],
                      "pubDate": 1796475603
                    },
                    {
                      "guid": "https://himalayas.app/companies/euro/jobs/dotnet-2",
                      "title": ".NET Cloud Developer",
                      "companyName": "EuroTech",
                      "description": "<p>.NET 9 and Docker</p>",
                      "applicationLink": "https://himalayas.app/companies/euro/jobs/dotnet-2?utm_source=api",
                      "locationRestrictions": ["Germany", "Austria", "Switzerland", "France"],
                      "pubDate": 1796475603
                    }
                  ]
                }
                """;
            }

            return """
            {
              "jobs": [
                {
                  "guid": "https://himalayas.app/companies/studio/jobs/unity-3",
                  "title": "Unity Tools Engineer",
                  "companyName": "Studio",
                  "description": "<p>Unity and C#</p>",
                  "applicationLink": "https://himalayas.app/companies/studio/jobs/unity-3?utm_source=api",
                  "locationRestrictions": [],
                  "pubDate": 1796475603
                }
              ]
            }
            """;
        });

        var jobs = await client.FetchJobsAsync();

        Assert.Equal(3, requestedUris.Count);
        Assert.Contains(requestedUris, u => u.Contains("q=C%23"));
        Assert.Contains(requestedUris, u => u.Contains("q=.NET"));
        Assert.Contains(requestedUris, u => u.Contains("q=Unity"));

        Assert.Equal(3, jobs.Count);

        var germanyJob = Assert.Single(jobs, j => j.ExternalId.EndsWith("dotnet-1"));
        Assert.Equal("Himalayas", germanyJob.Source);
        Assert.Equal("Acme GmbH", germanyJob.Company);
        Assert.Equal("Germany", germanyJob.Location);
        Assert.True(germanyJob.Remote);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1796475603), germanyJob.PublishedAt);

        var europeJob = Assert.Single(jobs, j => j.ExternalId.EndsWith("dotnet-2"));
        Assert.Equal("Europe / International", europeJob.Location);

        var worldwideJob = Assert.Single(jobs, j => j.ExternalId.EndsWith("unity-3"));
        Assert.Equal("Worldwide", worldwideJob.Location);
    }

    [Fact]
    public async Task FetchJobsAsync_WithCandidateProfile_UsesProfileKeywordsCappedAtFive()
    {
        var requestedUris = new List<string>();
        var client = CreateClient(req =>
        {
            requestedUris.Add(req.RequestUri!.PathAndQuery);
            return """{ "jobs": [] }""";
        });

        var profile = new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Keywords = ["Rust", "Go", "rust", " ", "Kubernetes", "PostgreSQL", "Docker", "Terraform", "AWS"]
        };

        await client.FetchJobsAsync(profile);

        Assert.Equal(5, requestedUris.Count);
        Assert.Contains(requestedUris, u => u.EndsWith("q=Rust"));
        Assert.Contains(requestedUris, u => u.EndsWith("q=Go"));
        Assert.Contains(requestedUris, u => u.EndsWith("q=Kubernetes"));
        Assert.Contains(requestedUris, u => u.EndsWith("q=PostgreSQL"));
        Assert.Contains(requestedUris, u => u.EndsWith("q=Docker"));
        Assert.DoesNotContain(requestedUris, u => u.Contains("Terraform"));
    }

    [Fact]
    public async Task FetchJobsAsync_WithEmptyProfileKeywords_FallsBackToDefaultQueries()
    {
        var requestedUris = new List<string>();
        var client = CreateClient(req =>
        {
            requestedUris.Add(req.RequestUri!.PathAndQuery);
            return """{ "jobs": [] }""";
        });

        var emptyProfile = new CandidateProfile
        {
            Id = CandidateProfile.ActiveProfileId,
            Keywords = ["", "  "]
        };

        await client.FetchJobsAsync(emptyProfile);

        Assert.Equal(3, requestedUris.Count);
        Assert.Contains(requestedUris, u => u.Contains("q=C%23"));
        Assert.Contains(requestedUris, u => u.Contains("q=.NET"));
        Assert.Contains(requestedUris, u => u.Contains("q=Unity"));
    }
}
