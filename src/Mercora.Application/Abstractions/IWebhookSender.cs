using Mercora.Application.Alerts;

namespace Mercora.Application.Abstractions;

public interface IWebhookSender
{
    Task<WebhookSendResult> SendAsync(
        string webhookUrl,
        string payloadJson,
        string eventType,
        Guid deliveryId,
        string? secret,
        CancellationToken cancellationToken);
}
