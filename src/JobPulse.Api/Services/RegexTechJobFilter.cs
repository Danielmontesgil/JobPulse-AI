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

    public JobFilterResult Evaluate(JobPosting job)
    {
        if (_regexIncluded is null)
        {
            return new JobFilterResult(false, "No tech keywords configured");
        }

        if (_regexExcluded is not null)
        {
            var excludedMatch = FindMatch(_regexExcluded, job);
            if (excludedMatch is not null)
            {
                return new JobFilterResult(false, $"Excluded by: {excludedMatch}");
            }
        }

        var includedMatch = FindMatch(_regexIncluded, job);
        if (includedMatch is not null)
        {
            return new JobFilterResult(true, null);
        }

        return new JobFilterResult(false, "No matching tech keyword");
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

    private static string? FindMatch(Regex regex, JobPosting job)
    {
        if (!string.IsNullOrEmpty(job.Title))
        {
            var titleMatch = regex.Match(job.Title);
            if (titleMatch.Success)
            {
                return titleMatch.Value;
            }
        }

        if (!string.IsNullOrEmpty(job.Description))
        {
            var descMatch = regex.Match(job.Description);
            if (descMatch.Success)
            {
                return descMatch.Value;
            }
        }

        return null;
    }
}
