using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JobPulse.Api.Data;
using JobPulse.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace JobPulse.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class JobPulsePostgresIntegrationTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task HealthEndpoint_ReturnsHealthy_AgainstRealPostgres()
    {
        using var client = fixture.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("healthy", payload.RootElement.GetProperty("status").GetString());
        Assert.Equal("connected", payload.RootElement.GetProperty("database").GetString());
    }

    [Fact]
    public async Task ProtectedEndpoint_EnforcesApiKeyAuthenticationEndToEnd()
    {
        using var anonymousClient = fixture.CreateClient();
        var missingKeyResponse = await anonymousClient.GetAsync("/api/applications");
        Assert.Equal(HttpStatusCode.Unauthorized, missingKeyResponse.StatusCode);

        anonymousClient.DefaultRequestHeaders.Add("X-Api-Key", "wrong-key");
        var wrongKeyResponse = await anonymousClient.GetAsync("/api/applications");
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKeyResponse.StatusCode);

        using var authClient = fixture.CreateAuthenticatedClient();
        var validKeyResponse = await authClient.GetAsync("/api/applications");
        Assert.Equal(HttpStatusCode.OK, validKeyResponse.StatusCode);
    }

    [Fact]
    public async Task JobPostings_CompositeUniqueIndex_RejectsDuplicateSourceAndExternalId()
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();

        db.JobPostings.Add(CreateJobPosting("Arbeitnow", "dup-100", "Backend Engineer"));
        await db.SaveChangesAsync();

        db.JobPostings.Add(CreateJobPosting("Arbeitnow", "dup-100", "Duplicate Backend Engineer"));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pgEx.SqlState);
    }

    [Fact]
    public async Task JobApplications_RestrictForeignKey_PreventsDeletingReferencedJobPosting()
    {
        var job = CreateJobPosting("Jobicy", "fk-200", ".NET Platform Engineer");

        using (var seedScope = fixture.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
            seedDb.JobPostings.Add(job);
            await seedDb.SaveChangesAsync();
        }

        using var authClient = fixture.CreateAuthenticatedClient();
        var upsertResponse = await authClient.PutAsJsonAsync(
            $"/api/jobs/{job.Id}/application",
            new JobApplicationUpsertDto("Applied", "Sent CV via career portal"));
        Assert.Equal(HttpStatusCode.OK, upsertResponse.StatusCode);

        using var deleteScope = fixture.Services.CreateScope();
        var deleteDb = deleteScope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
        var trackedJob = await deleteDb.JobPostings.SingleAsync(j => j.Id == job.Id);
        deleteDb.JobPostings.Remove(trackedJob);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => deleteDb.SaveChangesAsync());
        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, pgEx.SqlState);
    }

    [Fact]
    public async Task ApplicationsEndpoints_UpsertAndList_ExecutesRealInnerJoinAndStatusFilter()
    {
        var appliedJob = CreateJobPosting("Arbeitnow", "app-1", "Senior .NET Backend Engineer", matchScore: 88);
        var savedJob = CreateJobPosting("Himalayas", "app-2", "C# Cloud Developer", matchScore: 76);

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
            db.JobPostings.AddRange(appliedJob, savedJob);
            await db.SaveChangesAsync();
        }

        using var client = fixture.CreateAuthenticatedClient();

        // Create as Saved first (AppliedAt stays null)
        var createSaved = await client.PutAsJsonAsync(
            $"/api/jobs/{appliedJob.Id}/application",
            new JobApplicationUpsertDto("Saved", "Bookmarked"));
        Assert.Equal(HttpStatusCode.OK, createSaved.StatusCode);
        var savedDto = await createSaved.Content.ReadFromJsonAsync<JobApplicationDto>();
        Assert.NotNull(savedDto);
        Assert.Null(savedDto.AppliedAt);

        // Transition to Applied (AppliedAt auto-populated in UTC)
        var updateApplied = await client.PutAsJsonAsync(
            $"/api/jobs/{appliedJob.Id}/application",
            new JobApplicationUpsertDto("Applied", "Applied with tailored CV"));
        Assert.Equal(HttpStatusCode.OK, updateApplied.StatusCode);
        var appliedDto = await updateApplied.Content.ReadFromJsonAsync<JobApplicationDto>();
        Assert.NotNull(appliedDto);
        Assert.NotNull(appliedDto.AppliedAt);

        // Track second job as Saved
        var createSecond = await client.PutAsJsonAsync(
            $"/api/jobs/{savedJob.Id}/application",
            new JobApplicationUpsertDto("Saved", "Review later"));
        Assert.Equal(HttpStatusCode.OK, createSecond.StatusCode);

        // Filter by Applied -> verifies real SQL INNER JOIN + status filter
        var listResponse = await client.GetAsync("/api/applications?status=Applied");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var apps = await listResponse.Content.ReadFromJsonAsync<List<JobApplicationDto>>();
        Assert.NotNull(apps);
        var single = Assert.Single(apps);
        Assert.Equal(appliedJob.Id, single.JobPostingId);
        Assert.Equal("Applied", single.Status);
        Assert.Equal("Senior .NET Backend Engineer", single.JobTitle);
        Assert.Equal("Arbeitnow", single.Source);
        Assert.Equal(88, single.MatchScore);
    }

    [Fact]
    public async Task JobStatsEndpoint_ComputesRealPostgresGroupByAggregation()
    {
        var now = DateTimeOffset.UtcNow;

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
            db.JobPostings.AddRange(
                // Arbeitnow: 1 pending, 1 filteredOut, 1 AI-classified & notified (score 85), 1 permanently failed
                CreateJobPosting("Arbeitnow", "s-1", "Pending Role"),
                CreateJobPosting("Arbeitnow", "s-2", "Filtered Role", matchScore: 0, classifiedAt: now, filterReason: "No matching tech keyword"),
                CreateJobPosting("Arbeitnow", "s-3", "Great .NET Role", matchScore: 85, classifiedAt: now, notifiedAt: now),
                CreateJobPosting("Arbeitnow", "s-4", "Broken Role", classificationFailures: 3),
                // Jobicy: 1 AI-classified (score 72)
                CreateJobPosting("Jobicy", "s-5", "Remote C# Role", matchScore: 72, classifiedAt: now));
            await db.SaveChangesAsync();
        }

        using var client = fixture.CreateClient();
        var response = await client.GetAsync("/api/jobs/stats");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var stats = await response.Content.ReadFromJsonAsync<List<SourceStatsDto>>();
        Assert.NotNull(stats);
        Assert.Equal(2, stats.Count);

        var arbeitnow = stats[0];
        Assert.Equal("Arbeitnow", arbeitnow.Source);
        Assert.Equal(4, arbeitnow.Total);
        Assert.Equal(1, arbeitnow.Pending);
        Assert.Equal(1, arbeitnow.FilteredOut);
        Assert.Equal(1, arbeitnow.ClassifiedByAi);
        Assert.Equal(1, arbeitnow.Notified);
        Assert.Equal(1, arbeitnow.FailedPermanently);
        Assert.Equal(85, arbeitnow.BestScore);

        var jobicy = stats[1];
        Assert.Equal("Jobicy", jobicy.Source);
        Assert.Equal(1, jobicy.Total);
        Assert.Equal(1, jobicy.ClassifiedByAi);
        Assert.Equal(72, jobicy.BestScore);
    }

    [Fact]
    public async Task JobsEndpoint_FiltersEnglishOnlyMinScoreAndFilteredOnly_AgainstRealPostgres()
    {
        var now = DateTimeOffset.UtcNow;

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
            db.JobPostings.AddRange(
                CreateJobPosting("Arbeitnow", "f-1", "English High Match", matchScore: 90, requiresGerman: false, classifiedAt: now),
                CreateJobPosting("Arbeitnow", "f-2", "German High Match", matchScore: 95, requiresGerman: true, classifiedAt: now),
                CreateJobPosting("Arbeitnow", "f-3", "English Low Match", matchScore: 45, requiresGerman: false, classifiedAt: now),
                CreateJobPosting("Arbeitnow", "f-4", "Werkstudent Excluded", matchScore: 0, classifiedAt: now, filterReason: "Excluded by: Werkstudent"));
            await db.SaveChangesAsync();
        }

        using var client = fixture.CreateClient();

        var highEnglish = await client.GetFromJsonAsync<List<JobSummaryDto>>("/api/jobs?englishOnly=true&minScore=70");
        Assert.NotNull(highEnglish);
        var matched = Assert.Single(highEnglish);
        Assert.Equal("English High Match", matched.Title);
        Assert.Equal(90, matched.MatchScore);

        var filteredOnly = await client.GetFromJsonAsync<List<JobSummaryDto>>("/api/jobs?filteredOnly=true");
        Assert.NotNull(filteredOnly);
        var filtered = Assert.Single(filteredOnly);
        Assert.Equal("Werkstudent Excluded", filtered.Title);
        Assert.Equal("Excluded by: Werkstudent", filtered.FilterReason);
    }

    [Fact]
    public async Task JobsEndpoint_Unfiltered_OrdersScoredJobsBeforeUnclassifiedNulls_InPostgres()
    {
        var now = DateTimeOffset.UtcNow;

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
            db.JobPostings.AddRange(
                CreateJobPosting("Arbeitnow", "null-1", "Unclassified Newest", matchScore: null),
                CreateJobPosting("Arbeitnow", "score-70", "Mid Match", matchScore: 70, classifiedAt: now),
                CreateJobPosting("Arbeitnow", "score-92", "Top Match", matchScore: 92, classifiedAt: now));
            await db.SaveChangesAsync();
        }

        using var client = fixture.CreateClient();
        var jobs = await client.GetFromJsonAsync<List<JobSummaryDto>>("/api/jobs");

        Assert.NotNull(jobs);
        Assert.Equal(3, jobs.Count);
        Assert.Equal("Top Match", jobs[0].Title);
        Assert.Equal("Mid Match", jobs[1].Title);
        Assert.Equal("Unclassified Newest", jobs[2].Title);
        Assert.Null(jobs[2].MatchScore);
    }

    private static JobPosting CreateJobPosting(
        string source,
        string externalId,
        string title,
        int? matchScore = null,
        bool? requiresGerman = null,
        DateTimeOffset? classifiedAt = null,
        DateTimeOffset? notifiedAt = null,
        string? filterReason = null,
        int classificationFailures = 0) =>
        new()
        {
            Id = Guid.NewGuid(),
            Source = source,
            ExternalId = externalId,
            Title = title,
            Company = "Acme GmbH",
            Location = "Freiburg / Remote",
            Remote = true,
            Url = $"https://example.com/jobs/{externalId}",
            Description = "Backend C# / .NET / PostgreSQL role.",
            PublishedAt = DateTimeOffset.UtcNow,
            TechStack = ["C#", ".NET", "PostgreSQL"],
            MissingSkills = ["Kubernetes"],
            MatchScore = matchScore,
            RequiresGerman = requiresGerman,
            ClassifiedAt = classifiedAt,
            NotifiedAt = notifiedAt,
            FilterReason = filterReason,
            ClassificationFailures = classificationFailures
        };
}
