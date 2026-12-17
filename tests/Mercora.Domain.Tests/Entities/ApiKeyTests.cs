using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class ApiKeyTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_initializes_api_key_correctly()
    {
        var orgId = Guid.NewGuid();
        var expiresAt = Now.AddDays(30);
        var result = ApiKey.Create(orgId, "merc_live_", "hashed_sec_123", "Default Key", expiresAt, Now);

        result.IsSuccess.ShouldBeTrue();
        var key = result.Value;

        key.Id.ShouldNotBe(Guid.Empty);
        key.OrganizationId.ShouldBe(orgId);
        key.KeyPrefix.ShouldBe("merc_live_");
        key.HashedSecret.ShouldBe("hashed_sec_123");
        key.Name.ShouldBe("Default Key");
        key.IsActive.ShouldBeTrue();
        key.LastUsedAt.ShouldBeNull();
        key.ExpiresAt.ShouldBe(expiresAt);
        key.CreatedAt.ShouldBe(Now);
        key.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Create_fails_when_organization_id_is_empty()
    {
        var result = ApiKey.Create(Guid.Empty, "merc_live_", "hash", "Key", null, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_fails_when_prefix_is_invalid(string? invalidPrefix)
    {
        var result = ApiKey.Create(Guid.NewGuid(), invalidPrefix, "hash", "Key", null, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_fails_when_hashed_secret_is_invalid(string? invalidSecret)
    {
        var result = ApiKey.Create(Guid.NewGuid(), "merc_live_", invalidSecret, "Key", null, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Create_fails_when_expires_at_is_in_past()
    {
        var past = Now.AddDays(-1);
        var result = ApiKey.Create(Guid.NewGuid(), "merc_live_", "hash", "Key", past, Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void RecordUsage_updates_last_used_and_updated_at()
    {
        var key = ApiKey.Create(Guid.NewGuid(), "merc_live_", "hash", "Key", null, Now).Value;

        var usedAt = Now.AddMinutes(15);
        key.RecordUsage(usedAt);

        key.LastUsedAt.ShouldBe(usedAt);
        key.UpdatedAt.ShouldBe(usedAt);
    }

    [Fact]
    public void Revoke_sets_active_to_false()
    {
        var key = ApiKey.Create(Guid.NewGuid(), "merc_live_", "hash", "Key", null, Now).Value;

        var revokedAt = Now.AddHours(2);
        key.Revoke(revokedAt);

        key.IsActive.ShouldBeFalse();
        key.UpdatedAt.ShouldBe(revokedAt);
        key.IsValid(revokedAt.AddMinutes(5)).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_returns_false_when_expired()
    {
        var expiresAt = Now.AddDays(7);
        var key = ApiKey.Create(Guid.NewGuid(), "merc_live_", "hash", "Key", expiresAt, Now).Value;

        key.IsValid(Now.AddDays(1)).ShouldBeTrue();
        key.IsValid(expiresAt.AddSeconds(1)).ShouldBeFalse();
    }
}
