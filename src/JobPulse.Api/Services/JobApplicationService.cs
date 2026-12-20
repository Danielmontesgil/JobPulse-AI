using JobPulse.Api.Data;
using JobPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace JobPulse.Api.Services;

public class JobApplicationService
{
    public const int MaxNotesLength = 4000;

    public static readonly string ValidStatusesMessage =
        $"Valid statuses: {string.Join(", ", Enum.GetNames<ApplicationStatus>())}.";

    private readonly JobPulseDbContext _db;
    private readonly ILogger<JobApplicationService> _logger;

    public JobApplicationService(JobPulseDbContext db, ILogger<JobApplicationService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public static bool TryParseStatus(string? rawStatus, out ApplicationStatus status)
    {
        status = default;
        if (string.IsNullOrWhiteSpace(rawStatus))
        {
            return false;
        }

        var trimmed = rawStatus.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out status) && Enum.IsDefined(status);
    }

    public async Task<JobApplicationDto?> UpsertAsync(
        Guid jobPostingId,
        ApplicationStatus status,
        string? notes,
        DateTimeOffset? appliedAt,
        CancellationToken ct = default)
    {
        var job = await _db.JobPostings
            .AsNoTracking()
            .Where(j => j.Id == jobPostingId)
            .Select(j => new
            {
                j.Id,
                j.Title,
                j.Company,
                j.Source,
                j.Location,
                j.MatchScore,
                j.Url
            })
            .FirstOrDefaultAsync(ct);

        if (job is null)
        {
            return null;
        }

        var application = await _db.JobApplications
            .FirstOrDefaultAsync(a => a.JobPostingId == jobPostingId, ct);

        if (application is null)
        {
            application = new JobApplication
            {
                Id = Guid.NewGuid(),
                JobPostingId = jobPostingId
            };
            _db.JobApplications.Add(application);
        }

        application.Status = status;
        if (notes is not null)
        {
            application.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        }

        if (appliedAt.HasValue)
        {
            application.AppliedAt = appliedAt.Value.ToUniversalTime();
        }
        else if (status == ApplicationStatus.Applied && application.AppliedAt is null)
        {
            application.AppliedAt = DateTimeOffset.UtcNow;
        }

        application.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Upserted JobApplication for JobPosting {JobPostingId} with Status={Status}",
            jobPostingId, status);

        return new JobApplicationDto(
            application.Id,
            application.JobPostingId,
            application.Status.ToString(),
            application.Notes,
            application.AppliedAt,
            application.UpdatedAt,
            job.Title,
            job.Company,
            job.Source,
            job.Location,
            job.MatchScore,
            job.Url);
    }

    public async Task<IReadOnlyList<JobApplicationDto>> ListAsync(
        ApplicationStatus? status = null,
        int limit = 100,
        CancellationToken ct = default)
    {
        var query = _db.JobApplications.AsNoTracking().AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(a => a.Status == status.Value);
        }

        return await query
            .OrderByDescending(a => a.UpdatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(a => new JobApplicationDto(
                a.Id,
                a.JobPostingId,
                a.Status.ToString(),
                a.Notes,
                a.AppliedAt,
                a.UpdatedAt,
                a.JobPosting.Title,
                a.JobPosting.Company,
                a.JobPosting.Source,
                a.JobPosting.Location,
                a.JobPosting.MatchScore,
                a.JobPosting.Url))
            .ToListAsync(ct);
    }
}
