using System.Security.Cryptography;
using System.Text;
using Mercora.Application.Abstractions;
using Mercora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Security;

public sealed class ApiKeyValidator(
    AppDbContext dbContext,
    TimeProvider timeProvider) : IApiKeyValidator
{
    public async Task<ApiKeyAuthenticationResult> ValidateKeyAsync(
        string rawApiKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawApiKey))
        {
            return ApiKeyAuthenticationResult.Failure("API key cannot be empty.");
        }

        var trimmedKey = rawApiKey.Trim();
        var delimiterIndex = trimmedKey.LastIndexOf('_');
        var prefix = delimiterIndex >= 0 ? trimmedKey[..(delimiterIndex + 1)] : string.Empty;
        var secret = delimiterIndex >= 0 ? trimmedKey[(delimiterIndex + 1)..] : trimmedKey;

        var hashedSecret = HashSecret(secret);

        var apiKey = await dbContext.ApiKeys
            .FirstOrDefaultAsync(
                k => (prefix == string.Empty || k.KeyPrefix == prefix) && k.HashedSecret == hashedSecret,
                cancellationToken);

        if (apiKey is null)
        {
            return ApiKeyAuthenticationResult.Failure("Invalid API key.");
        }

        var now = timeProvider.GetUtcNow();

        if (!apiKey.IsValid(now))
        {
            return ApiKeyAuthenticationResult.Failure("API key is revoked or expired.");
        }

        apiKey.RecordUsage(now);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ApiKeyAuthenticationResult.Success(apiKey.Id, apiKey.OrganizationId, apiKey.Name);
    }

    public static string HashSecret(string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
