using System.Text.Json.Serialization;

namespace JobPulse.Api.Clients;

public record RemotiveResponse([property: JsonPropertyName("jobs")] List<RemotiveJob> Jobs);

public record RemotiveJob(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("company_name")] string CompanyName,
    [property: JsonPropertyName("publication_date")] string CreatedAt,
    [property: JsonPropertyName("candidate_required_location")] string Location,
    [property: JsonPropertyName("description")] string Description
);