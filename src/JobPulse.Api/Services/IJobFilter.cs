using JobPulse.Api.Models;

namespace JobPulse.Api.Services;

public record JobFilterResult(bool IsMatch, string? Reason);

public interface IJobFilter
{
    JobFilterResult Evaluate(JobPosting job, CandidateProfile? profile = null);
}
