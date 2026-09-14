using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;

namespace Mercora.Application.Tests.Fakes;

internal sealed class FakeUserRepository : IUserRepository
{
    private readonly HashSet<string> _emails;

    public FakeUserRepository(params string[] existingEmails) => _emails = [.. existingEmails];

    public List<User> Added { get; } = [];

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken)
        => Task.FromResult(_emails.Contains(normalizedEmail));

    public Task<Result> AddAsync(User user, CancellationToken cancellationToken)
    {
        Added.Add(user);
        _emails.Add(user.Email);

        return Task.FromResult(Result.Ok());
    }

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
        => Task.FromResult(Added.FirstOrDefault(user => user.Email == normalizedEmail));

    public Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken)
        => Task.FromResult(Added.FirstOrDefault(user => user.Id == id));
}
