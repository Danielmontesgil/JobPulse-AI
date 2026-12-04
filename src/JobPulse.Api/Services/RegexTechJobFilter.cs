using System.Text.RegularExpressions;
using JobPulse.Api.Models;
using Microsoft.Extensions.Options;

namespace JobPulse.Api.Services;

public class TechJobFilterOptions
{
    public List<string> Keywords { get; set; } = [];
    public List<string> ExcludeKeywords { get; set; } = [];
}

public class RegexTechJobFilter : IJobFilter
{
    private readonly Regex? _regexIncluded;
    private readonly Regex? _regexExcluded;
    
    public RegexTechJobFilter(IOptions<TechJobFilterOptions> options)
    {
        _regexIncluded = BuildRegex(options.Value.Keywords);
        _regexExcluded = BuildRegex(options.Value.ExcludeKeywords);
    }

    public bool IsMatch(JobPosting job)
    {
        if (_regexIncluded is null)
        {
            return false;
        }

        if (_regexExcluded == null)
        {
            return Matches(_regexIncluded, job);
        }

        var excluded = Matches(_regexExcluded, job);
        
        if (excluded)
        {
            return false;
        }

        return Matches(_regexIncluded, job);
    }

    private static Regex? BuildRegex(List<string> keywords)
    {
        var escaped = keywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(Regex.Escape)
            .ToList();

        if (escaped.Count == 0)
        {
            return null;
        }
        
        var pattern = $"(?<!\\w)(?:{string.Join('|', escaped)})(?!\\w)";
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));
    }

    private static bool Matches(Regex regex, JobPosting job)
    {
        return (!string.IsNullOrEmpty(job.Title) && regex.IsMatch(job.Title))
               || (!string.IsNullOrEmpty(job.Description) && regex.IsMatch(job.Description));
    }
}