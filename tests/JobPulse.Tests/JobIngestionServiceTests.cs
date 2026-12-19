using JobPulse.Api.Clients;
using JobPulse.Api.Data;
using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobPulse.Tests;

public class JobIngestionServiceTests
{
    private sealed class FakeJobSource(string name, Func<IReadOnlyList<JobPosting>> fetcher) : IJobSource
    {
        public string SourceName => name;

        public Task<IReadOnlyList<JobPosting>> FetchJobsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(fetcher());
    }

    private static JobPulseDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<JobPulseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new JobPulseDbContext(options);
    }

    private static JobPosting MakeJob(string source, string externalId, string title) => new()
    {
        Id = Guid.NewGuid(),
        Source = source,
        ExternalId = externalId,
        Title = title,
        Company = "Acme",
        Location = "Germany",
        Url = "https://example.com/" + externalId,
        Description = "C# .NET"
    };

    [Fact]
    public async Task IngestJobSourcesAsync_DeduplicatesExistingAndIsolatesFailingSource()
    {
        await using var db = CreateInMemoryDb();
        db.JobPostings.Add(MakeJob("Himalayas", "existing-1", "Already stored"));
        await db.SaveChangesAsync();

        var failingSource = new FakeJobSource("BrokenSource", () => throw new HttpRequestException("503"));
        var workingSource = new FakeJobSource("Himalayas", () =>
        [
            MakeJob("Himalayas", "existing-1", "Duplicate of stored"),
            MakeJob("Himalayas", "new-1", "Fresh .NET role"),
            MakeJob("Himalayas", "new-1", "Duplicate in same batch")
        ]);

        var service = new JobIngestionService(
            [failingSource, workingSource],
            db,
            NullLogger<JobIngestionService>.Instance);

        var result = await service.IngestJobSourcesAsync();

        Assert.Equal(3, result.Fetched);
        Assert.Equal(1, result.Inserted);
        Assert.Equal(2, result.Skipped);
        Assert.Equal(2, await db.JobPostings.CountAsync());
    }
}
