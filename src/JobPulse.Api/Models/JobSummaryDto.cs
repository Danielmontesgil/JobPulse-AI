namespace JobPulse.Api.Models;

public record JobSummaryDto(
    Guid Id,
    string Source,
    string Title,
    string Company,
    string Location,
    bool Remote,
    string? Summary,
    string? FilterReason,
    string Url,
    int? MatchScore,
    DateTimeOffset? ClassifiedAt);
