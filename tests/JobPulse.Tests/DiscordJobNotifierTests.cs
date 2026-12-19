using System.Net;
using System.Text.Json;
using JobPulse.Api.Models;
using JobPulse.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace JobPulse.Tests;

public class DiscordJobNotifierTests
{
    private sealed class CapturingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }
            return responder(request);
        }
    }

    private static JobPosting SampleJob(string? summary = "Great .NET role.") => new()
    {
        Id = Guid.NewGuid(),
        Source = "Himalayas",
        ExternalId = "job-1",
        Title = "Backend .NET Engineer",
        Company = "Acme GmbH",
        Location = "Germany",
        Remote = true,
        Url = "https://example.com/job-1",
        MatchScore = 85,
        Summary = summary
    };

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://discord.com/api/webhooks/123/abc")]
    [InlineData("https://evil.com/api/webhooks/123/abc")]
    [InlineData("https://discord.com/other/path")]
    [InlineData("not-a-uri")]
    public async Task NotifyAsync_MissingOrSuspiciousWebhookUrl_ReturnsFalseWithoutSendingHttp(string webhookUrl)
    {
        var handler = new CapturingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var notifier = new DiscordJobNotifier(
            new HttpClient(handler),
            Options.Create(new NotifierOptions { WebhookUrl = webhookUrl }),
            NullLogger<DiscordJobNotifier>.Instance);

        var sent = await notifier.NotifyAsync(SampleJob());

        Assert.False(sent);
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task NotifyAsync_ValidWebhookAndLongSummary_TruncatesTo2000CharsAndDisablesMentions()
    {
        var handler = new CapturingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var notifier = new DiscordJobNotifier(
            new HttpClient(handler),
            Options.Create(new NotifierOptions { WebhookUrl = "https://discord.com/api/webhooks/12345/token" }),
            NullLogger<DiscordJobNotifier>.Instance);

        var longSummary = new string('A', 2500);
        var sent = await notifier.NotifyAsync(SampleJob(longSummary));

        Assert.True(sent);
        Assert.NotNull(handler.LastBody);

        using var doc = JsonDocument.Parse(handler.LastBody!);
        var content = doc.RootElement.GetProperty("content").GetString()!;
        Assert.Equal(2000, content.Length);
        Assert.EndsWith("...", content);

        var allowedParse = doc.RootElement
            .GetProperty("allowed_mentions")
            .GetProperty("parse")
            .EnumerateArray()
            .ToList();
        Assert.Empty(allowedParse);
    }

    [Fact]
    public async Task NotifyAsync_DiscordReturnsError_ThrowsHttpRequestException()
    {
        var handler = new CapturingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest));
        var notifier = new DiscordJobNotifier(
            new HttpClient(handler),
            Options.Create(new NotifierOptions { WebhookUrl = "https://discord.com/api/webhooks/12345/token" }),
            NullLogger<DiscordJobNotifier>.Instance);

        await Assert.ThrowsAsync<HttpRequestException>(() => notifier.NotifyAsync(SampleJob()));
    }
}
