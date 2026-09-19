using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class PasswordResetTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Future = Now.AddHours(1);

    [Fact]
    public void Create_succeeds_with_valid_input()
    {
        var result = PasswordResetToken.Create(42, "secure-token-value", Future, Now);

        result.IsSuccess.ShouldBeTrue();
        result.Value.UserId.ShouldBe(42);
        result.Value.Token.ShouldBe("secure-token-value");
        result.Value.ExpiresAt.ShouldBe(Future);
        result.Value.IsUsed.ShouldBeFalse();
        result.Value.CreatedAt.ShouldBe(Now);
        result.Value.UpdatedAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_fails_without_token(string? token)
    {
        var result = PasswordResetToken.Create(42, token, Future, Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Fact]
    public void Create_fails_when_expires_at_is_in_past()
    {
        var past = Now.AddMinutes(-1);
        var result = PasswordResetToken.Create(42, "token", past, Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Fact]
    public void Create_fails_when_expires_at_equals_now()
    {
        var result = PasswordResetToken.Create(42, "token", Now, Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
    }

    [Fact]
    public void MarkAsUsed_sets_flag_and_updates_timestamp()
    {
        var token = PasswordResetToken.Create(42, "token", Future, Now).Value;
        var later = Now.AddMinutes(15);

        token.MarkAsUsed(later);

        token.IsUsed.ShouldBeTrue();
        token.UpdatedAt.ShouldBe(later);
    }
}
