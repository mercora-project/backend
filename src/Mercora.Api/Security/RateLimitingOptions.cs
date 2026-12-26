namespace Mercora.Api.Security;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public int AuthPermitLimitPerMinute { get; set; } = 20;

    public int ApiPermitLimitPerMinute { get; set; } = 600;
}
