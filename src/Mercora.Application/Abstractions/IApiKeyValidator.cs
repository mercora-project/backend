namespace Mercora.Application.Abstractions;

public sealed record ApiKeyAuthenticationResult(
    bool IsSuccess,
    Guid? ApiKeyId = null,
    Guid? OrganizationId = null,
    string? KeyName = null,
    string? ErrorMessage = null)
{
    public static ApiKeyAuthenticationResult Success(Guid apiKeyId, Guid organizationId, string keyName)
        => new(true, apiKeyId, organizationId, keyName);

    public static ApiKeyAuthenticationResult Failure(string errorMessage)
        => new(false, ErrorMessage: errorMessage);
}

public interface IApiKeyValidator
{
    Task<ApiKeyAuthenticationResult> ValidateKeyAsync(string rawApiKey, CancellationToken cancellationToken);
}
