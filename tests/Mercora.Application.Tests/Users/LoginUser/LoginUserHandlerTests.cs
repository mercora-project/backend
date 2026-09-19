using Mercora.Application.Tests.Fakes;
using Mercora.Application.Users.LoginUser;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Application.Tests.Users.LoginUser;

public class LoginUserHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);

    private static LoginUserHandler CreateHandler(FakeUserRepository users, FakePasswordHasher? hasher = null, FakeTokenProvider? tokenProvider = null)
        => new(new LoginUserValidator(), users, hasher ?? new FakePasswordHasher(), tokenProvider ?? new FakeTokenProvider());

    [Fact]
    public async Task Logs_in_with_valid_credentials()
    {
        var user = User.Create("kian@example.com", "Kian", "hashed:correct-horse-battery", Now).Value;
        var users = new FakeUserRepository(user);
        var handler = CreateHandler(users);

        var result = await handler.HandleAsync(
            new LoginUserCommand("kian@example.com", "correct-horse-battery"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Email.ShouldBe("kian@example.com");
        result.Value.DisplayName.ShouldBe("Kian");
        result.Value.Token.ShouldStartWith("fake-jwt-token-for-");
    }

    [Fact]
    public async Task Normalizes_email_on_login()
    {
        var user = User.Create("kian@example.com", "Kian", "hashed:correct-horse-battery", Now).Value;
        var users = new FakeUserRepository(user);
        var handler = CreateHandler(users);

        var result = await handler.HandleAsync(
            new LoginUserCommand("  KIAN@example.com ", "correct-horse-battery"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Email.ShouldBe("kian@example.com");
    }

    [Fact]
    public async Task Fails_when_user_does_not_exist()
    {
        var users = new FakeUserRepository();
        var handler = CreateHandler(users);

        var result = await handler.HandleAsync(
            new LoginUserCommand("unknown@example.com", "correct-horse-battery"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Fails_when_password_is_incorrect()
    {
        var user = User.Create("kian@example.com", "Kian", "hashed:correct-horse-battery", Now).Value;
        var users = new FakeUserRepository(user);
        var handler = CreateHandler(users);

        var result = await handler.HandleAsync(
            new LoginUserCommand("kian@example.com", "wrong-password-here"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Unauthorized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Rejects_invalid_email(string? email)
    {
        var users = new FakeUserRepository();
        var handler = CreateHandler(users);

        var result = await handler.HandleAsync(
            new LoginUserCommand(email, "correct-horse-battery"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    public async Task Rejects_invalid_password(string? password)
    {
        var users = new FakeUserRepository();
        var handler = CreateHandler(users);

        var result = await handler.HandleAsync(
            new LoginUserCommand("kian@example.com", password),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }
}
