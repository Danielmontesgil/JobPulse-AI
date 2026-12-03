using JobPulse.Api.Models;

namespace JobPulse.Api.Services;

public interface IJobFilter
{
    bool IsMatch(JobPosting job);
}