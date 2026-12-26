namespace Mercora.Api.Security;

public sealed class InternalAuthOptions
{
    public const string SectionName = "InternalAuth";

    public const string HeaderName = "X-Internal-Key";

    public string ApiKey { get; set; } = string.Empty;
}
