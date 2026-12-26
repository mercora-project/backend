using System.Security.Cryptography;
using System.Text;
using Mercora.Api.Security;
using Microsoft.Extensions.Options;

namespace Mercora.Api.Filters;

public sealed class InternalApiKeyFilter(IOptions<InternalAuthOptions> options) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var configuredKey = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return TypedResults.Problem(
                title: "Unauthorized",
                detail: "Internal API key is not configured or invalid.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!context.HttpContext.Request.Headers.TryGetValue(InternalAuthOptions.HeaderName, out var headerValues))
        {
            return TypedResults.Problem(
                title: "Unauthorized",
                detail: "Internal API key is not configured or invalid.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var providedKey = headerValues.ToString();
        var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
        var providedBytes = Encoding.UTF8.GetBytes(providedKey);

        if (expectedBytes.Length != providedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
        {
            return TypedResults.Problem(
                title: "Unauthorized",
                detail: "Internal API key is not configured or invalid.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        return await next(context);
    }
}
