using Mercora.Application.Tests.Fakes;
using Mercora.Application.Users.ResetPassword;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Application.Tests.Users.ResetPassword;

public class ResetPasswordHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Future = Now.AddHours(1);
    private static readonly DateTimeOffset Past = Now.AddHours(-1);

    private static ResetPasswordHandler CreateHandler(
        FakePasswordResetTokenRepository tokens,
        FakeUserRepository users,
        FakePasswordHasher? hasher = null,
        TimeProvider? timeProvider = null)
        => new(
            new ResetPasswordValidator(),
            tokens,
            users,
            hasher ?? new FakePasswordHasher(),
            timeProvider ?? new FixedTimeProvider(Now));

    [Fact]
    public async Task Resets_password_with_valid_token()
    {
        var user = User.Create("kian@example.com", "Kian", "old-hash", Now).Value;
        var users = new FakeUserRepository(user);
        var token = PasswordResetToken.Create(user.Id, "valid-token-123", Future, Now).Value;
        var tokens = new FakePasswordResetTokenRepository(token);
        var handler = CreateHandler(tokens, users);

        var result = await handler.HandleAsync(
            new ResetPasswordCommand("valid-token-123", "new-secure-password-123"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        user.PasswordHash.ShouldBe("hashed:new-secure-password-123");
        token.IsUsed.ShouldBeTrue();
        tokens.SavedChanges.ShouldBeTrue();
    }

    [Fact]
    public async Task Fails_when_token_not_found()
    {
        var users = new FakeUserRepository();
        var tokens = new FakePasswordResetTokenRepository();
        var handler = CreateHandler(tokens, users);

        var result = await handler.HandleAsync(
            new ResetPasswordCommand("non-existent-token", "new-secure-password-123"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Fact]
    public async Task Fails_when_token_is_already_used()
    {
        var user = User.Create("kian@example.com", "Kian", "old-hash", Now).Value;
        var users = new FakeUserRepository(user);
        var token = PasswordResetToken.Create(user.Id, "already-used-token", Future, Now).Value;
        token.MarkAsUsed(Now);
        var tokens = new FakePasswordResetTokenRepository(token);
        var handler = CreateHandler(tokens, users);

        var result = await handler.HandleAsync(
            new ResetPasswordCommand("already-used-token", "new-secure-password-123"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Fact]
    public async Task Fails_when_token_is_expired()
    {
        var user = User.Create("kian@example.com", "Kian", "old-hash", Now.AddDays(-2)).Value;
        var users = new FakeUserRepository(user);
        // Created in the past, expired before Now
        var token = PasswordResetToken.Create(user.Id, "expired-token", Now.AddMinutes(-5), Now.AddDays(-1)).Value;
        var tokens = new FakePasswordResetTokenRepository(token);
        var handler = CreateHandler(tokens, users);

        var result = await handler.HandleAsync(
            new ResetPasswordCommand("expired-token", "new-secure-password-123"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Fact]
    public async Task Fails_when_associated_user_does_not_exist()
    {
        var token = PasswordResetToken.Create(999, "valid-token-no-user", Future, Now).Value;
        var tokens = new FakePasswordResetTokenRepository(token);
        var users = new FakeUserRepository(); // no user with id 999
        var handler = CreateHandler(tokens, users);

        var result = await handler.HandleAsync(
            new ResetPasswordCommand("valid-token-no-user", "new-secure-password-123"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.NotFound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Rejects_empty_token(string? token)
    {
        var tokens = new FakePasswordResetTokenRepository();
        var users = new FakeUserRepository();
        var handler = CreateHandler(tokens, users);

        var result = await handler.HandleAsync(
            new ResetPasswordCommand(token, "new-secure-password-123"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    public async Task Rejects_weak_new_password(string? newPassword)
    {
        var tokens = new FakePasswordResetTokenRepository();
        var users = new FakeUserRepository();
        var handler = CreateHandler(tokens, users);

        var result = await handler.HandleAsync(
            new ResetPasswordCommand("some-token", newPassword),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }
}
