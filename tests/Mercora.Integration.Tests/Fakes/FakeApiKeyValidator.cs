using Mercora.Application.Abstractions;

namespace Mercora.Integration.Tests.Fakes;

public sealed class FakeApiKeyValidator : IApiKeyValidator
{
    public bool ShouldSucceed { get; set; } = true;
    public Guid ApiKeyId { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; } = Guid.NewGuid();
    public string KeyName { get; set; } = "Production Key";

    public Task<ApiKeyAuthenticationResult> ValidateKeyAsync(string rawApiKey, CancellationToken cancellationToken)
    {
        if (ShouldSucceed && rawApiKey == "valid_key_123")
        {
            return Task.FromResult(ApiKeyAuthenticationResult.Success(ApiKeyId, OrganizationId, KeyName));
        }

        return Task.FromResult(ApiKeyAuthenticationResult.Failure("Invalid or revoked API key."));
    }
}
