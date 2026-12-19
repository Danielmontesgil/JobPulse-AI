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
    private sealed record CachedProfileRegexes(string Fingerprint, Regex? Included, Regex? Excluded);

    private readonly Regex? _defaultIncluded;
    private readonly Regex? _defaultExcluded;
    private volatile CachedProfileRegexes? _cachedProfileRegexes;

    public RegexTechJobFilter(IOptions<TechJobFilterOptions> options)
    {
        _defaultIncluded = BuildRegex(options.Value.Keywords);
        _defaultExcluded = BuildRegex(options.Value.ExcludeKeywords);
    }

    public JobFilterResult Evaluate(JobPosting job, CandidateProfile? profile = null)
    {
        var (regexIncluded, regexExcluded) = ResolveRegexes(profile);

        if (regexIncluded is null)
        {
            return new JobFilterResult(false, "No tech keywords configured");
        }

        if (regexExcluded is not null)
        {
            var excludedMatch = FindMatch(regexExcluded, job);
            if (excludedMatch is not null)
            {
                return new JobFilterResult(false, $"Excluded by: {excludedMatch}");
            }
        }

        var includedMatch = FindMatch(regexIncluded, job);
        if (includedMatch is not null)
        {
            return new JobFilterResult(true, null);
        }

        return new JobFilterResult(false, "No matching tech keyword");
    }

    private (Regex? Included, Regex? Excluded) ResolveRegexes(CandidateProfile? profile)
    {
        if (profile is null || profile.Keywords.Count == 0)
        {
            return (_defaultIncluded, _defaultExcluded);
        }

        var fingerprint = BuildFingerprint(profile.Keywords, profile.ExcludeKeywords);
        var cached = _cachedProfileRegexes;
        if (cached is not null && string.Equals(cached.Fingerprint, fingerprint, StringComparison.Ordinal))
        {
            return (cached.Included, cached.Excluded);
        }

        var compiled = new CachedProfileRegexes(
            fingerprint,
            BuildRegex(profile.Keywords),
            BuildRegex(profile.ExcludeKeywords));

        _cachedProfileRegexes = compiled;
        return (compiled.Included, compiled.Excluded);
    }

    private static string BuildFingerprint(List<string> keywords, List<string> excludeKeywords)
        => $"{string.Join('\u001f', keywords)}\u001e{string.Join('\u001f', excludeKeywords)}";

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
