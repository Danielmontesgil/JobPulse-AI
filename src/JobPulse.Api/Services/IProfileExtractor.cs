namespace JobPulse.Api.Services;

public record ExtractedProfile(
    string Summary,
    List<string> TargetRoles,
    string TargetSeniority,
    string PreferredLocations,
    string Languages,
    List<string> Keywords,
    List<string> ExcludeKeywords);

public interface IProfileExtractor
{
    Task<ExtractedProfile> ExtractFromCvTextAsync(string cvText, CancellationToken cancellationToken = default);
}
