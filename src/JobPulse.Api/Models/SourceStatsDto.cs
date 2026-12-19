namespace JobPulse.Api.Models;

public record SourceStatsDto(
    string Source,
    int Total,
    int Pending,
    int FilteredOut,
    int ClassifiedByAi,
    int Notified,
    int FailedPermanently,
    int? BestScore);
