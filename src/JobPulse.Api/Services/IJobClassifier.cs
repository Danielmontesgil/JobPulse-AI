using JobPulse.Api.Models;

namespace JobPulse.Api.Services;

public record JobClassification(
    bool RequiresGerman,
    List<string> TechStack,
    string? CloudProvider,
    int MatchScore,
    List<string> MissingSkills,
    string Summary
);

public interface IJobClassifier
{
    Task<JobClassification> ClassifyAsync(JobPosting job, CancellationToken cancellationToken = default);
}