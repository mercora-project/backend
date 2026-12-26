using Mercora.Application.Organizations;
using Mercora.Application.Tests.Fakes;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Application.Tests.Organizations;

public class OrganizationHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Create_list_rotate_and_revoke_api_keys_enforcing_org_isolation()
    {
        var orgRepo = new FakeOrganizationRepository();
        var org1 = Organization.Create("Org One", "one@example.com", 500, SubscriptionTier.Starter10K, Now).Value;
        var org2 = Organization.Create("Org Two", "two@example.com", 100, SubscriptionTier.Starter10K, Now).Value;
        orgRepo.Organizations.AddRange([org1, org2]);

        var handlers = new OrganizationHandlers(orgRepo, new FixedTimeProvider(Now));

        var created = await handlers.CreateApiKeyAsync(org1.Id, "Primary Key", CancellationToken.None);
        created.IsSuccess.ShouldBeTrue();
        created.Value.KeyPrefix.ShouldBe("mrc_live_");
        created.Value.PlaintextKey.ShouldStartWith("mrc_live_");

        var delimiter = created.Value.PlaintextKey.LastIndexOf('_');
        var secretPart = created.Value.PlaintextKey[(delimiter + 1)..];
        var storedKey = orgRepo.ApiKeys.Single(k => k.Id == created.Value.Id);
        storedKey.HashedSecret.ShouldBe(ApiKeySecretGenerator.HashSecret(secretPart));

        var listed = await handlers.ListApiKeysAsync(org1.Id, CancellationToken.None);
        listed.Count.ShouldBe(1);
        listed[0].KeyPrefix.ShouldBe("mrc_live_");
        listed[0].IsActive.ShouldBeTrue();

        var crossOrgRevoke = await handlers.RevokeApiKeyAsync(org2.Id, created.Value.Id, CancellationToken.None);
        crossOrgRevoke.IsFailure.ShouldBeTrue();
        crossOrgRevoke.Error.Code.ShouldBe(ErrorCodes.NotFound);

        var rotated = await handlers.RotateApiKeyAsync(org1.Id, created.Value.Id, CancellationToken.None);
        rotated.IsSuccess.ShouldBeTrue();
        rotated.Value.Id.ShouldNotBe(created.Value.Id);
        rotated.Value.PlaintextKey.ShouldNotBe(created.Value.PlaintextKey);
        orgRepo.ApiKeys.Single(k => k.Id == created.Value.Id).IsActive.ShouldBeFalse();
        orgRepo.ApiKeys.Single(k => k.Id == rotated.Value.Id).IsActive.ShouldBeTrue();

        var revoke = await handlers.RevokeApiKeyAsync(org1.Id, rotated.Value.Id, CancellationToken.None);
        revoke.IsSuccess.ShouldBeTrue();
        orgRepo.ApiKeys.Single(k => k.Id == rotated.Value.Id).IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task RotateApiKeyAsync_clears_expired_expiration_date()
    {
        var orgRepo = new FakeOrganizationRepository();
        var org = Organization.Create("Org Exp", "exp@example.com", 100, SubscriptionTier.Starter10K, Now).Value;
        orgRepo.Organizations.Add(org);

        var (prefix, _, hash) = ApiKeySecretGenerator.Generate();
        var expiredKey = ApiKey.Create(org.Id, prefix, hash, "Expiring Key", Now.AddHours(1), Now).Value;
        orgRepo.ApiKeys.Add(expiredKey);

        var later = Now.AddHours(2);
        var handlers = new OrganizationHandlers(orgRepo, new FixedTimeProvider(later));

        var rotated = await handlers.RotateApiKeyAsync(org.Id, expiredKey.Id, CancellationToken.None);
        rotated.IsSuccess.ShouldBeTrue();

        var storedOld = orgRepo.ApiKeys.Single(k => k.Id == expiredKey.Id);
        var storedNew = orgRepo.ApiKeys.Single(k => k.Id == rotated.Value.Id);
        storedOld.IsActive.ShouldBeFalse();
        storedNew.IsActive.ShouldBeTrue();
        storedNew.ExpiresAt.ShouldBeNull();
    }
}
