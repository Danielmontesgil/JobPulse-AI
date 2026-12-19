using JobPulse.Api.Data;
using Microsoft.EntityFrameworkCore;
using JobPulse.Api.Clients;
using JobPulse.Api.Models;
using JobPulse.Api.Security;
using JobPulse.Api.Services;
using JobPulse.Api.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<JobPulseDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddHttpClient<IJobSource, ArbeitnowClient>(client =>
{
    client.BaseAddress = new Uri("https://www.arbeitnow.com/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddHttpClient<IJobSource, RemotiveClient>(client =>
{
    client.BaseAddress = new Uri("https://remotive.com/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddHttpClient<IJobSource, HimalayasClient>(client =>
{
    client.BaseAddress = new Uri("https://himalayas.app/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddScoped<JobIngestionService>();
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection("Gemini"));
builder.Services.AddHttpClient<IJobClassifier, GeminiJobClassifier>(client =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
})
.AddStandardResilienceHandler(options =>
{
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(90);
    options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
});
builder.Services.Configure<NotifierOptions>(builder.Configuration.GetSection("Notifier"));
builder.Services.AddHttpClient<IJobNotifier, DiscordJobNotifier>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddScoped<JobNotificationService>();
builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection("Worker"));
if (builder.Configuration.GetValue<bool>("Worker:Enabled", true))
{
    builder.Services.AddHostedService<JobIngestionWorker>();
}
builder.Services.Configure<TechJobFilterOptions>(builder.Configuration.GetSection("TechJobFilter"));
builder.Services.AddSingleton<IJobFilter, RegexTechJobFilter>();
builder.Services.AddScoped<JobClassificationService>();

builder.Services.Configure<ApiSecurityOptions>(builder.Configuration.GetSection("Security"));

var app = builder.Build();

if (app.Configuration.GetValue<bool>("ApplyMigrationsOnStartup"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
    await db.Database.MigrateAsync();
}

app.MapGet("/health", async (JobPulseDbContext db, CancellationToken ct) =>
{
    var dbHealthy = await db.Database.CanConnectAsync(ct);
    var payload = new
    {
        status = dbHealthy ? "healthy" : "unhealthy",
        service = "JobPulse.Api",
        database = dbHealthy ? "connected" : "disconnected",
        utcNow = DateTime.UtcNow
    };

    return dbHealthy
        ? Results.Ok(payload)
        : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.MapGet("/api/info", () => Results.Ok(new
{
    name = "JobPulse-AI",
    version = "0.1.0",
    environment = app.Environment.EnvironmentName
}));

app.MapPost("/api/jobs/ingest", async (JobIngestionService ingestion, CancellationToken ct) =>
{
    var result = await ingestion.IngestJobSourcesAsync(ct);
    return Results.Ok(result);
}).AddEndpointFilter<ApiKeyEndpointFilter>();

app.MapGet("/api/jobs", async (
    JobPulseDbContext db,
    CancellationToken ct,
    int limit = 20,
    bool? englishOnly = null,
    int? minScore = null,
    bool? filteredOnly = null) =>
{
    var query = db.JobPostings.AsNoTracking().AsQueryable();

    if (englishOnly == true)
    {
        query = query.Where(j => j.RequiresGerman == false);
    }

    if (minScore.HasValue)
    {
        query = query.Where(j => j.MatchScore >= minScore.Value);
    }

    if (filteredOnly == true)
    {
        query = query.Where(j => j.FilterReason != null);
    }

    var jobs = await query
        .OrderByDescending(j => j.MatchScore)
        .ThenByDescending(j => j.PublishedAt)
        .Take(Math.Clamp(limit, 1, 100))
        .Select(j => new JobSummaryDto(
            j.Id, j.Source, j.Title, j.Company, j.Location, j.Remote,
            j.Summary, j.FilterReason, j.Url, j.MatchScore, j.ClassifiedAt))
        .ToListAsync(ct);

    return Results.Ok(jobs);
});

app.MapGet("/api/jobs/stats", async (JobPulseDbContext db, CancellationToken ct) =>
{
    var stats = await db.JobPostings
        .AsNoTracking()
        .GroupBy(j => j.Source)
        .OrderByDescending(g => g.Count())
        .Select(g => new SourceStatsDto(
            g.Key,
            g.Count(),
            g.Count(j => j.ClassifiedAt == null && j.ClassificationFailures < 3),
            g.Count(j => j.FilterReason != null),
            g.Count(j => j.ClassifiedAt != null && j.FilterReason == null),
            g.Count(j => j.NotifiedAt != null),
            g.Count(j => j.ClassifiedAt == null && j.ClassificationFailures >= 3),
            g.Max(j => j.MatchScore)))
        .ToListAsync(ct);

    return Results.Ok(stats);
});

app.MapPost("/api/jobs/{id:guid}/classify", async (
    Guid id,
    JobPulseDbContext db,
    IJobClassifier classifier,
    CancellationToken ct,
    bool force = false) =>
{
    var job = await db.JobPostings.FirstOrDefaultAsync(j => j.Id == id, ct);
    if (job is null)
    {
        return Results.NotFound(new { error = $"Job {id} not found." });
    }

    if (job.ClassifiedAt is null || force)
    {
        var classification = await classifier.ClassifyAsync(job, ct);
        job.RequiresGerman = classification.RequiresGerman;
        job.TechStack = classification.TechStack;
        job.CloudProvider = classification.CloudProvider;
        job.MatchScore = classification.MatchScore;
        job.MissingSkills = classification.MissingSkills;
        job.Summary = classification.Summary;
        job.FilterReason = null;
        job.ClassifiedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
    }

    return Results.Ok(job);
}).AddEndpointFilter<ApiKeyEndpointFilter>();

app.MapPost("/api/jobs/classify-pending", async (
    JobClassificationService classificationService,
    CancellationToken ct,
    int maxAiCalls = 5) =>
{
    var result = await classificationService.ClassifyPendingAsync(Math.Clamp(maxAiCalls, 1, 20), ct);
    return Results.Ok(result);
}).AddEndpointFilter<ApiKeyEndpointFilter>();

app.Run();
