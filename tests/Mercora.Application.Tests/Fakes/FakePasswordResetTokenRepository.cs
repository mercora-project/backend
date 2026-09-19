using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;

namespace Mercora.Application.Tests.Fakes;

internal sealed class FakePasswordResetTokenRepository : IPasswordResetTokenRepository
{
    public List<PasswordResetToken> Tokens { get; } = [];

    public bool SavedChanges { get; private set; }

    public FakePasswordResetTokenRepository(params PasswordResetToken[] tokens) => Tokens.AddRange(tokens);

    public Task<PasswordResetToken?> GetByTokenAsync(string token, CancellationToken cancellationToken)
        => Task.FromResult(Tokens.FirstOrDefault(t => t.Token == token));

    public Task AddAsync(PasswordResetToken token, CancellationToken cancellationToken)
    {
        Tokens.Add(token);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(PasswordResetToken token, CancellationToken cancellationToken)
    {
        Tokens.Remove(token);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SavedChanges = true;
        return Task.CompletedTask;
    }
}
