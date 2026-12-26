using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mercora.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(AppDbContext context) : IUserRepository
{
    private const string UniqueViolation = "23505";

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken)
        => context.Users.AnyAsync(user => user.Email == normalizedEmail, cancellationToken);

    public async Task<Result> AddAsync(User user, CancellationToken cancellationToken)
    {
        context.Users.Add(user);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            context.Entry(user).State = EntityState.Detached;

            return Result.Fail(Error.Conflict("Email is already registered."));
        }

        return Result.Ok();
    }

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
        => context.Users.FirstOrDefaultAsync(user => user.Email == normalizedEmail, cancellationToken);

    public Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken)
        => context.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => context.SaveChangesAsync(cancellationToken);
}
