namespace Mercora.Api.Security;

public static class StartupConfigurationGuard
{
    public static void ValidateSecrets(IConfiguration configuration, bool isDevelopment)
    {
        if (isDevelopment)
        {
            return;
        }

        var jwtSecret = configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(jwtSecret) ||
            jwtSecret.Length < 32 ||
            jwtSecret.Contains("development-key", StringComparison.OrdinalIgnoreCase) ||
            jwtSecret.Contains("change-me", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Jwt:Secret must be a strong secret of at least 32 characters in non-development environments.");
        }

        var internalKey = configuration["InternalAuth:ApiKey"];
        if (string.IsNullOrWhiteSpace(internalKey) ||
            internalKey.Contains("change-me", StringComparison.OrdinalIgnoreCase) ||
            internalKey.Contains("dev-internal-key", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("InternalAuth:ApiKey must be configured with a non-default secret in non-development environments.");
        }
    }
}
