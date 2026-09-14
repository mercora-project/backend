using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence.Repositories;

internal sealed class PasswordResetTokenRepository(AppDbContext context) : IPasswordResetTokenRepository
{
    public Task<PasswordResetToken?> GetByTokenAsync(string token, CancellationToken cancellationToken)
        => context.PasswordResetTokens.FirstOrDefaultAsync(t => t.Token == token, cancellationToken);

    public async Task AddAsync(PasswordResetToken token, CancellationToken cancellationToken)
    {
        context.PasswordResetTokens.Add(token);
        await context.SaveChangesAsync(cancellationToken);
    }

    public Task DeleteAsync(PasswordResetToken token, CancellationToken cancellationToken)
    {
        context.PasswordResetTokens.Remove(token);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => context.SaveChangesAsync(cancellationToken);
}
