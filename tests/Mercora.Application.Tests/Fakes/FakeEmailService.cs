using Mercora.Application.Abstractions;

namespace Mercora.Application.Tests.Fakes;

internal sealed class FakeEmailService : IEmailService
{
    public List<EmailMessage> SentMessages { get; } = [];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        SentMessages.Add(message);
        return Task.CompletedTask;
    }
}
