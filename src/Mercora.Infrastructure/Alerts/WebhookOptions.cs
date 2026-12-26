namespace Mercora.Infrastructure.Alerts;

public sealed class WebhookOptions
{
    public const string SectionName = "Webhooks";

    public bool AllowPrivateNetworks { get; set; } = false;

    public int TimeoutSeconds { get; set; } = 10;
}
