using System.Text.Json.Serialization;

namespace JobPulse.Api.Clients;

public class JobicyResponse
{
    [JsonPropertyName("jobs")]
    public List<JobicyJob> Jobs { get; set; } = [];
}

public class JobicyJob
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("jobTitle")]
    public string JobTitle { get; set; } = string.Empty;

    [JsonPropertyName("companyName")]
    public string CompanyName { get; set; } = string.Empty;

    [JsonPropertyName("jobGeo")]
    public string JobGeo { get; set; } = string.Empty;

    [JsonPropertyName("jobDescription")]
    public string JobDescription { get; set; } = string.Empty;

    [JsonPropertyName("pubDate")]
    public string PubDate { get; set; } = string.Empty;
}
