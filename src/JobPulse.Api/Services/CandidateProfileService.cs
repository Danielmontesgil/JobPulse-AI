using System.Security.Cryptography;
using System.Text;
using JobPulse.Api.Data;
using JobPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace JobPulse.Api.Services;

public record ProfileExtractionResult(CandidateProfile Profile, bool FromCache);

public class CandidateProfileService
{
    private readonly JobPulseDbContext _db;
    private readonly IProfileExtractor _profileExtractor;
    private readonly ILogger<CandidateProfileService> _logger;

    public CandidateProfileService(
        JobPulseDbContext db,
        IProfileExtractor profileExtractor,
        ILogger<CandidateProfileService> logger)
    {
        _db = db;
        _profileExtractor = profileExtractor;
        _logger = logger;
    }

    public Task<CandidateProfile?> GetActiveAsync(CancellationToken ct = default)
        => _db.CandidateProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == CandidateProfile.ActiveProfileId, ct);

    public Task<CandidateProfile> UpsertManualAsync(CandidateProfileUpdateDto dto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Summary))
        {
            throw new ArgumentException("Profile summary is required.", nameof(dto));
        }

        // Preserve existing CvHash so accidental re-uploads of the same CV do not overwrite manual edits.
        return UpsertInternalAsync(
            dto.Summary,
            dto.TargetRoles,
            dto.TargetSeniority,
            dto.PreferredLocations,
            dto.Languages,
            dto.Keywords,
            dto.ExcludeKeywords,
            cvHash: null,
            ct);
    }

    public async Task<ProfileExtractionResult> ExtractAndSaveFromCvTextAsync(
        string cvText,
        bool force = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cvText))
        {
            throw new ArgumentException("CV text cannot be empty.", nameof(cvText));
        }

        var cvHash = ComputeCvHash(cvText);
        if (!force)
        {
            var existing = await GetActiveAsync(ct);
            if (existing is not null && string.Equals(existing.CvHash, cvHash, StringComparison.Ordinal))
            {
                _logger.LogInformation("CV hash matched active candidate profile; skipping Gemini extraction.");
                return new ProfileExtractionResult(existing, FromCache: true);
            }
        }

        var extracted = await _profileExtractor.ExtractFromCvTextAsync(cvText, ct);
        if (string.IsNullOrWhiteSpace(extracted.Summary))
        {
            throw new InvalidOperationException(
                "Profile extraction returned an empty summary. Please retry or update the profile manually.");
        }

        var saved = await UpsertInternalAsync(
            extracted.Summary,
            extracted.TargetRoles,
            extracted.TargetSeniority,
            extracted.PreferredLocations,
            extracted.Languages,
            extracted.Keywords,
            extracted.ExcludeKeywords,
            cvHash,
            ct);

        _logger.LogInformation("Extracted and saved candidate profile from CV (Force={Force}).", force);
        return new ProfileExtractionResult(saved, FromCache: false);
    }

    internal static string ComputeCvHash(string cvText)
    {
        var normalized = cvText
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();

        var bytes = Encoding.UTF8.GetBytes(normalized);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private async Task<CandidateProfile> UpsertInternalAsync(
        string summary,
        List<string>? targetRoles,
        string? targetSeniority,
        string? preferredLocations,
        string? languages,
        List<string>? keywords,
        List<string>? excludeKeywords,
        string? cvHash,
        CancellationToken ct)
    {
        var profile = await _db.CandidateProfiles
            .FirstOrDefaultAsync(p => p.Id == CandidateProfile.ActiveProfileId, ct);

        if (profile is null)
        {
            profile = new CandidateProfile { Id = CandidateProfile.ActiveProfileId };
            _db.CandidateProfiles.Add(profile);
        }

        profile.Summary = summary.Trim();
        profile.TargetRoles = NormalizeList(targetRoles);
        profile.TargetSeniority = targetSeniority?.Trim() ?? string.Empty;
        profile.PreferredLocations = preferredLocations?.Trim() ?? string.Empty;
        profile.Languages = languages?.Trim() ?? string.Empty;
        profile.Keywords = NormalizeList(keywords);
        profile.ExcludeKeywords = NormalizeList(excludeKeywords);
        if (cvHash is not null)
        {
            profile.CvHash = cvHash;
        }
        profile.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        return profile;
    }

    private static List<string> NormalizeList(List<string>? items)
    {
        if (items is null)
        {
            return [];
        }

        return items
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
