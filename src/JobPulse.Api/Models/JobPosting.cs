namespace JobPulse.Api.Models;

public class JobPosting
{
    public Guid Id { get; set; }
    public string Source { get; set; } = string.Empty;
    public string ExternalId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public bool Remote { get; set; }
    public string Url { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset IngestedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool? RequiresGerman { get; set; }
    public List<string>? TechStack { get; set; }
    public string? CloudProvider { get; set; }
    public int? MatchScore { get; set; }
    public List<string>? MissingSkills { get; set; }
    public string? Summary { get; set; }
    public DateTimeOffset? ClassifiedAt { get; set; }
    public int ClassificationFailures { get; set; }
    public DateTimeOffset? NotifiedAt { get; set; }
    public string? FilterReason { get; set; }
}