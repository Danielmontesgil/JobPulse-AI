namespace JobPulse.Api.Models;

public class CandidateProfile
{
    public const int ActiveProfileId = 1;

    public int Id { get; set; } = ActiveProfileId;
    public string Summary { get; set; } = string.Empty;
    public List<string> TargetRoles { get; set; } = [];
    public string TargetSeniority { get; set; } = string.Empty;
    public string PreferredLocations { get; set; } = string.Empty;
    public string Languages { get; set; } = string.Empty;
    public List<string> Keywords { get; set; } = [];
    public List<string> ExcludeKeywords { get; set; } = [];
    public string? CvHash { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public record CandidateProfileUpdateDto(
    string Summary,
    List<string> TargetRoles,
    string TargetSeniority,
    string PreferredLocations,
    string Languages,
    List<string> Keywords,
    List<string> ExcludeKeywords);

public record CvTextRequest(string CvText);
