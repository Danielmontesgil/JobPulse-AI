namespace JobPulse.Api.Models;

public enum ApplicationStatus
{
    Saved,
    Applied,
    Interview,
    Offer,
    Rejected
}

public class JobApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid JobPostingId { get; set; }
    public JobPosting JobPosting { get; set; } = null!;
    public ApplicationStatus Status { get; set; } = ApplicationStatus.Saved;
    public string? Notes { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public record JobApplicationUpsertDto(
    string Status,
    string? Notes = null,
    DateTimeOffset? AppliedAt = null);

public record JobApplicationDto(
    Guid Id,
    Guid JobPostingId,
    string Status,
    string? Notes,
    DateTimeOffset? AppliedAt,
    DateTimeOffset UpdatedAt,
    string JobTitle,
    string Company,
    string Source,
    string Location,
    int? MatchScore,
    string Url);
