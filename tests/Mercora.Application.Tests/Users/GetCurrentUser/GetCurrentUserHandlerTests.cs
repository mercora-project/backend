using Mercora.Application.Tests.Fakes;
using Mercora.Application.Users.GetCurrentUser;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Application.Tests.Users.GetCurrentUser;

public class GetCurrentUserHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Returns_user_when_found()
    {
        var user = User.Create("kian@example.com", "Kian", "hash", Now).Value;
        var users = new FakeUserRepository(user);
        var handler = new GetCurrentUserHandler(users);

        var result = await handler.HandleAsync(
            new GetCurrentUserQuery(user.Id),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Id.ShouldBe(user.Id);
        result.Value.Email.ShouldBe("kian@example.com");
        result.Value.DisplayName.ShouldBe("Kian");
        result.Value.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public async Task Fails_with_not_found_when_user_does_not_exist()
    {
        var users = new FakeUserRepository();
        var handler = new GetCurrentUserHandler(users);

        var result = await handler.HandleAsync(
            new GetCurrentUserQuery(999),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.NotFound);
    }
}
