using System.Text.Json.Serialization;

namespace JobPulse.Api.Clients;

public record HimalayasResponse([property: JsonPropertyName("jobs")] List<HimalayasJob> Jobs);

public record HimalayasJob(
    [property: JsonPropertyName("guid")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("companyName")] string CompanyName,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("applicationLink")] string Url,
    [property: JsonPropertyName("locationRestrictions")] List<string> Location,
    [property: JsonPropertyName("pubDate")] long CreatedAt
);