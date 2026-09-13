using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_succeeds_with_valid_input()
    {
        var result = User.Create("kian@example.com", "Kian", "hash", Now);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Email.ShouldBe("kian@example.com");
        result.Value.DisplayName.ShouldBe("Kian");
        result.Value.IsActive.ShouldBeTrue();
        result.Value.CreatedAt.ShouldBe(Now);
        result.Value.UpdatedAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData("  KIAN@Example.COM  ", "kian@example.com")]
    [InlineData("Kian@Example.com", "kian@example.com")]
    public void Create_normalizes_email(string input, string expected)
    {
        User.Create(input, null, "hash", Now).Value.Email.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_collapses_blank_display_name_to_null(string? displayName)
    {
        User.Create("kian@example.com", displayName, "hash", Now).Value.DisplayName.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_fails_without_email(string? email)
    {
        var result = User.Create(email, "Kian", "hash", Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("invalid");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_fails_without_password_hash(string? passwordHash)
    {
        var result = User.Create("kian@example.com", "Kian", passwordHash, Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("invalid");
    }

    [Fact]
    public void Create_rejects_non_utc_timestamp()
    {
        var tehran = new DateTimeOffset(2026, 8, 31, 12, 0, 0, TimeSpan.FromHours(3.5));

        Should.Throw<ArgumentException>(() => User.Create("kian@example.com", "Kian", "hash", tehran));
    }

    [Fact]
    public void Mutators_reject_non_utc_timestamp()
    {
        var user = User.Create("kian@example.com", "Kian", "hash", Now).Value;
        var tehran = new DateTimeOffset(2026, 8, 31, 12, 0, 0, TimeSpan.FromHours(3.5));

        Should.Throw<ArgumentException>(() => user.ChangeDisplayName("Other", tehran));
        Should.Throw<ArgumentException>(() => user.SetPasswordHash("other", tehran));
        Should.Throw<ArgumentException>(() => user.Deactivate(tehran));
        Should.Throw<ArgumentException>(() => user.Activate(tehran));
    }

    [Fact]
    public void Deactivate_clears_is_active_and_advances_updated_at()
    {
        var user = User.Create("kian@example.com", "Kian", "hash", Now).Value;
        var later = Now.AddHours(1);

        user.Deactivate(later);

        user.IsActive.ShouldBeFalse();
        user.UpdatedAt.ShouldBe(later);
        user.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Reading_value_of_failed_result_throws()
    {
        var result = User.Create(null, "Kian", "hash", Now);

        Should.Throw<InvalidOperationException>(() => result.Value);
    }
}
