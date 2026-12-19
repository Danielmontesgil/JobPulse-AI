using JobPulse.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace JobPulse.Tests;

public class ApiKeyEndpointFilterTests
{
    private static EndpointFilterInvocationContext CreateContext(string? apiKeyHeader = null)
    {
        var httpContext = new DefaultHttpContext();
        if (apiKeyHeader is not null)
        {
            httpContext.Request.Headers["X-Api-Key"] = apiKeyHeader;
        }

        return new DefaultEndpointFilterInvocationContext(httpContext);
    }

    [Fact]
    public async Task InvokeAsync_ValidApiKey_CallsNext()
    {
        var filter = new ApiKeyEndpointFilter(Options.Create(new ApiSecurityOptions { AdminApiKey = "super-secret" }));
        var nextCalled = false;

        var result = await filter.InvokeAsync(CreateContext("super-secret"), _ =>
        {
            nextCalled = true;
            return ValueTask.FromResult<object?>(Results.Ok("passed"));
        });

        Assert.True(nextCalled);
        Assert.IsType<Ok<string>>(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("wrong-key")]
    public async Task InvokeAsync_MissingOrInvalidApiKey_ReturnsUnauthorized(string? providedHeader)
    {
        var filter = new ApiKeyEndpointFilter(Options.Create(new ApiSecurityOptions { AdminApiKey = "super-secret" }));
        var nextCalled = false;

        var result = await filter.InvokeAsync(CreateContext(providedHeader), _ =>
        {
            nextCalled = true;
            return ValueTask.FromResult<object?>(Results.Ok());
        });

        Assert.False(nextCalled);
        Assert.IsType<UnauthorizedHttpResult>(result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task InvokeAsync_EmptyConfiguredKey_FailsClosedWithUnauthorized(string configuredKey)
    {
        var filter = new ApiKeyEndpointFilter(Options.Create(new ApiSecurityOptions { AdminApiKey = configuredKey }));
        var nextCalled = false;

        var result = await filter.InvokeAsync(CreateContext("anything"), _ =>
        {
            nextCalled = true;
            return ValueTask.FromResult<object?>(Results.Ok());
        });

        Assert.False(nextCalled);
        Assert.IsType<UnauthorizedHttpResult>(result);
    }
}
