using JobPulse.Api.Data;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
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
builder.Services.AddHttpClient<IJobSource, JobicyClient>(client =>
{
    client.BaseAddress = new Uri("https://jobicy.com/");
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
builder.Services.AddSingleton<ICvTextExtractor, PdfPigCvTextExtractor>();
builder.Services.AddHttpClient<IProfileExtractor, GeminiProfileExtractor>(client =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
})
.AddStandardResilienceHandler(options =>
{
    options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
    options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(90);
    options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
});
builder.Services.AddScoped<CandidateProfileService>();
builder.Services.AddScoped<JobApplicationService>();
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

app.MapGet("/api/info", () =>
{
    var gitSha = app.Configuration["App:GitSha"] ?? "local";
    var shortSha = gitSha.Length > 7 ? gitSha[..7] : gitSha;
    return Results.Ok(new
    {
        name = "JobPulse-AI",
        version = "0.1.0",
        commit = shortSha,
        builtAt = app.Configuration["App:BuildTime"] ?? "local",
        environment = app.Environment.EnvironmentName
    });
});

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
        .OrderByDescending(j => j.MatchScore.HasValue)
        .ThenByDescending(j => j.MatchScore)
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
        var activeProfile = await db.CandidateProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == CandidateProfile.ActiveProfileId, ct);

        var classification = await classifier.ClassifyAsync(job, activeProfile, ct);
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

app.MapPut("/api/jobs/{id:guid}/application", async (
    Guid id,
    JobApplicationUpsertDto dto,
    JobApplicationService applicationService,
    CancellationToken ct) =>
{
    if (!JobApplicationService.TryParseStatus(dto.Status, out var status))
    {
        return Results.BadRequest(new { error = $"Invalid status '{dto.Status}'. {JobApplicationService.ValidStatusesMessage}" });
    }

    if (dto.Notes is not null && dto.Notes.Length > JobApplicationService.MaxNotesLength)
    {
        return Results.BadRequest(new { error = $"Notes cannot exceed {JobApplicationService.MaxNotesLength} characters." });
    }

    var result = await applicationService.UpsertAsync(id, status, dto.Notes, dto.AppliedAt, ct);
    return result is null
        ? Results.NotFound(new { error = $"Job {id} not found." })
        : Results.Ok(result);
}).AddEndpointFilter<ApiKeyEndpointFilter>();

app.MapGet("/api/applications", async (
    JobApplicationService applicationService,
    CancellationToken ct,
    string? status = null,
    int limit = 100) =>
{
    ApplicationStatus? parsedStatus = null;
    if (!string.IsNullOrWhiteSpace(status))
    {
        if (!JobApplicationService.TryParseStatus(status, out var validStatus))
        {
            return Results.BadRequest(new { error = $"Invalid status '{status}'. {JobApplicationService.ValidStatusesMessage}" });
        }

        parsedStatus = validStatus;
    }

    var applications = await applicationService.ListAsync(parsedStatus, limit, ct);
    return Results.Ok(applications);
}).AddEndpointFilter<ApiKeyEndpointFilter>();

app.MapGet("/api/profile", async (CandidateProfileService profileService, CancellationToken ct) =>
{
    var profile = await profileService.GetActiveAsync(ct);

    return profile is null
        ? Results.NotFound(new { error = "No candidate profile configured yet." })
        : Results.Ok(profile);
}).AddEndpointFilter<ApiKeyEndpointFilter>();

app.MapPut("/api/profile", async (
    CandidateProfileUpdateDto dto,
    CandidateProfileService profileService,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(dto.Summary))
    {
        return Results.BadRequest(new { error = "Profile summary is required." });
    }

    var profile = await profileService.UpsertManualAsync(dto, ct);
    return Results.Ok(profile);
}).AddEndpointFilter<ApiKeyEndpointFilter>();

app.MapPost("/api/profile/from-cv", async (
    HttpContext httpContext,
    ICvTextExtractor cvExtractor,
    CandidateProfileService profileService,
    CancellationToken ct,
    bool force = false) =>
{
    const long maxPdfBytes = 2 * 1024 * 1024;
    const int maxMultipartBytes = (int)(maxPdfBytes + 64 * 1024);
    var request = httpContext.Request;
    string cvText;

    if (request.HasFormContentType)
    {
        IFormCollection form;
        try
        {
            var formOptions = new FormOptions
            {
                MultipartBodyLengthLimit = maxMultipartBytes,
                MemoryBufferThreshold = maxMultipartBytes
            };
            form = await request.ReadFormAsync(formOptions, ct);
        }
        catch (InvalidDataException)
        {
            return Results.BadRequest(new { error = "Invalid multipart form data or file exceeds the 2 MB size limit." });
        }

        var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
        {
            return Results.BadRequest(new { error = "Upload a non-empty PDF file in form field 'file'." });
        }

        if (file.Length > maxPdfBytes)
        {
            return Results.BadRequest(new { error = "PDF file exceeds the 2 MB size limit." });
        }

        await using var uploadStream = file.OpenReadStream();
        using var memoryStream = new MemoryStream((int)file.Length);
        await uploadStream.CopyToAsync(memoryStream, ct);
        memoryStream.Position = 0;

        try
        {
            cvText = cvExtractor.ExtractTextFromPdf(memoryStream);
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    }
    else if (request.HasJsonContentType())
    {
        CvTextRequest? body;
        try
        {
            body = await request.ReadFromJsonAsync<CvTextRequest>(ct);
        }
        catch (System.Text.Json.JsonException)
        {
            return Results.BadRequest(new { error = "Invalid JSON payload. Expected { \"cvText\": \"...\" }." });
        }

        if (body is null || string.IsNullOrWhiteSpace(body.CvText))
        {
            return Results.BadRequest(new { error = "Provide non-empty 'cvText' in JSON or upload a PDF file." });
        }

        cvText = body.CvText;
    }
    else
    {
        return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    }

    try
    {
        var result = await profileService.ExtractAndSaveFromCvTextAsync(cvText, force, ct);
        httpContext.Response.Headers["X-Profile-Cache"] = result.FromCache ? "hit" : "miss";
        return Results.Ok(result.Profile);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status502BadGateway);
    }
})
.WithMetadata(new RequestSizeLimitAttribute(2 * 1024 * 1024 + 64 * 1024))
.DisableAntiforgery()
.AddEndpointFilter<ApiKeyEndpointFilter>();

app.Run();

public partial class Program;
