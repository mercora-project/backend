using Mercora.Application.Tests.Fakes;
using Mercora.Application.Users.ForgotPassword;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Application.Tests.Users.ForgotPassword;

public class ForgotPasswordHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);

    private static ForgotPasswordHandler CreateHandler(
        FakeUserRepository users,
        FakePasswordResetTokenRepository tokens,
        FakeEmailService emailService)
        => new(
            new ForgotPasswordValidator(),
            users,
            tokens,
            emailService,
            new FixedTimeProvider(Now));

    [Fact]
    public async Task Sends_password_reset_email_when_user_exists()
    {
        var user = User.Create("kian@example.com", "Kian", "hash", Now).Value;
        var users = new FakeUserRepository(user);
        var tokens = new FakePasswordResetTokenRepository();
        var emailService = new FakeEmailService();
        var handler = CreateHandler(users, tokens, emailService);

        var result = await handler.HandleAsync(
            new ForgotPasswordCommand("kian@example.com"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();

        tokens.Tokens.Count.ShouldBe(1);
        tokens.Tokens[0].UserId.ShouldBe(user.Id);
        tokens.Tokens[0].ExpiresAt.ShouldBe(Now.AddHours(1));
        tokens.SavedChanges.ShouldBeTrue();

        emailService.SentMessages.Count.ShouldBe(1);
        emailService.SentMessages[0].To.ShouldBe("kian@example.com");
        emailService.SentMessages[0].Body.ShouldContain(tokens.Tokens[0].Token);
    }

    [Fact]
    public async Task Normalizes_email_before_user_lookup()
    {
        var user = User.Create("kian@example.com", "Kian", "hash", Now).Value;
        var users = new FakeUserRepository(user);
        var tokens = new FakePasswordResetTokenRepository();
        var emailService = new FakeEmailService();
        var handler = CreateHandler(users, tokens, emailService);

        var result = await handler.HandleAsync(
            new ForgotPasswordCommand("  KIAN@example.com  "),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        tokens.Tokens.Count.ShouldBe(1);
        emailService.SentMessages.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Returns_success_without_sending_email_when_user_not_found()
    {
        var users = new FakeUserRepository(); // no user
        var tokens = new FakePasswordResetTokenRepository();
        var emailService = new FakeEmailService();
        var handler = CreateHandler(users, tokens, emailService);

        var result = await handler.HandleAsync(
            new ForgotPasswordCommand("unknown@example.com"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        tokens.Tokens.ShouldBeEmpty();
        emailService.SentMessages.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Rejects_invalid_email(string? email)
    {
        var users = new FakeUserRepository();
        var tokens = new FakePasswordResetTokenRepository();
        var emailService = new FakeEmailService();
        var handler = CreateHandler(users, tokens, emailService);

        var result = await handler.HandleAsync(
            new ForgotPasswordCommand(email),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
        tokens.Tokens.ShouldBeEmpty();
        emailService.SentMessages.ShouldBeEmpty();
    }
}
