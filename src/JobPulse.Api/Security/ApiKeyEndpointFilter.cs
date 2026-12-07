using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace JobPulse.Api.Security;

public class ApiSecurityOptions
{
    public string AdminApiKey { get; set; } = string.Empty;
}

public class ApiKeyEndpointFilter : IEndpointFilter
{
    private readonly ApiSecurityOptions _options;
    
    public ApiKeyEndpointFilter(IOptions<ApiSecurityOptions> options)
    {
        _options = options.Value;
    }
    
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Request.Headers.TryGetValue("X-Api-Key", out var providedKey);
        if (!string.IsNullOrWhiteSpace(_options.AdminApiKey) && !string.IsNullOrWhiteSpace(providedKey))
        {
            var providedBytes = Encoding.UTF8.GetBytes(providedKey.ToString());
            var expectedBytes = Encoding.UTF8.GetBytes(_options.AdminApiKey);
            
            if (CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes))
            {
                return await next(context);
            }
        }
        
        return Results.Unauthorized();
    }
}