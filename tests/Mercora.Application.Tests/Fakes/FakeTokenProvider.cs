using Mercora.Application.Abstractions;
using Mercora.Domain.Entities;

namespace Mercora.Application.Tests.Fakes;

internal sealed class FakeTokenProvider : ITokenProvider
{
    public string Create(User user) => $"fake-jwt-token-for-{user.Id}";
}
