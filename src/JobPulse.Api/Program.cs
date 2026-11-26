using JobPulse.Api.Data;
using Microsoft.EntityFrameworkCore;
using JobPulse.Api.Clients;
using JobPulse.Api.Services;
using JobPulse.Api.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<JobPulseDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddHttpClient<ArbeitnowClient>(client =>
{
    client.BaseAddress = new Uri("https://www.arbeitnow.com/");
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services.AddScoped<JobIngestionService>();

builder.Services.AddHostedService<JobIngestionWorker>();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "JobPulse.Api",
    utcNow = DateTime.UtcNow
}));

app.MapGet("/api/info", () => Results.Ok(new
{
    name = "JobPulse-AI",
    version = "0.1.0",
    environment = app.Environment.EnvironmentName
}));

app.MapPost("/api/jobs/ingest", async (JobIngestionService ingestion, CancellationToken ct) =>
{
    var result = await ingestion.IngestArbeitnowAsync(ct);
    return Results.Ok(result);
});

app.MapGet("/api/jobs", async (JobPulseDbContext db, CancellationToken ct, int limit = 20) =>
{
    var jobs = await db.JobPostings
        .AsNoTracking()
        .OrderByDescending(j => j.PublishedAt)
        .Take(Math.Clamp(limit, 1, 100))
        .ToListAsync(ct);

    return Results.Ok(jobs);
});

app.Run();
