using Mercora.Domain.Entities;

namespace Mercora.Application.Abstractions;

public interface IPasswordResetTokenRepository
{
    Task<PasswordResetToken?> GetByTokenAsync(string token, CancellationToken cancellationToken);

    Task AddAsync(PasswordResetToken token, CancellationToken cancellationToken);

    Task DeleteAsync(PasswordResetToken token, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}