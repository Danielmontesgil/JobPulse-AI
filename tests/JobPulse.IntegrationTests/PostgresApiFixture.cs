using JobPulse.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace JobPulse.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresApiFixture>
{
    public const string Name = "Postgres";
}

public sealed class PostgresApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestAdminApiKey = "integration-test-admin-key";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("jobpulse_test")
        .WithUsername("jobpulse")
        .WithPassword("jobpulse_test_pw")
        .Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _postgres.GetConnectionString(),
                ["Worker:Enabled"] = "false",
                ["ApplyMigrationsOnStartup"] = "false",
                ["Security:AdminApiKey"] = TestAdminApiKey,
                ["Gemini:ApiKey"] = string.Empty,
                ["Notifier:WebhookUrl"] = string.Empty
            });
        });
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        finally
        {
            await _postgres.DisposeAsync();
        }
    }

    public async Task ResetDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<JobPulseDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            """TRUNCATE TABLE "JobApplications", "JobPostings", "CandidateProfiles" RESTART IDENTITY CASCADE;""");
    }

    public HttpClient CreateAuthenticatedClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", TestAdminApiKey);
        return client;
    }
}
