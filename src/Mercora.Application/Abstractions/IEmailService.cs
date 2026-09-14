namespace Mercora.Application.Abstractions;

public sealed record EmailMessage(string To, string Subject, string Body, bool IsHtml = false);

public interface IEmailService
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}