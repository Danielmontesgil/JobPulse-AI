using System.Text.RegularExpressions;
using JobPulse.Api.Models;
using Microsoft.Extensions.Options;

namespace JobPulse.Api.Services;

public class TechJobFilterOptions
{
    public List<string> Keywords { get; set; } = [];
}

public class RegexTechJobFilter : IJobFilter
{
    private readonly Regex? _regex;
    
    public RegexTechJobFilter(IOptions<TechJobFilterOptions> options)
    {
        var escaped = options.Value.Keywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(Regex.Escape)
            .ToList();

        if (escaped.Count == 0)
        {
            _regex = null;
            return;
        }

        var pattern = $"(?<!\\w)(?:{string.Join('|', escaped)})(?!\\w)";
        _regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));
    }

    public bool IsMatch(JobPosting job)
    {
        if (_regex is null)
        {
            return false;
        }

        return (!string.IsNullOrEmpty(job.Title) && _regex.IsMatch(job.Title))
               || (!string.IsNullOrEmpty(job.Description) && _regex.IsMatch(job.Description));
    }
}