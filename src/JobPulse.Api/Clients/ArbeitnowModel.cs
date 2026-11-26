using System.Text.Json.Serialization;

namespace JobPulse.Api.Clients;

public record ArbeitnowResponse([property: JsonPropertyName("data")] List<ArbeitnowJob> Data);

public record ArbeitnowJob(
        [property: JsonPropertyName("slug")] string Slug,
        [property: JsonPropertyName("company_name")] string CompanyName,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("description")] string Description,
        [property: JsonPropertyName("remote")] bool Remote,
        [property: JsonPropertyName("url")] string Url,
        [property: JsonPropertyName("location")] string Location,
        [property: JsonPropertyName("created_at")] long CreatedAt
);
