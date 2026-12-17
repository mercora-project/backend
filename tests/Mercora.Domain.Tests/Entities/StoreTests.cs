using Mercora.Domain.Entities;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class StoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_initializes_store_with_defaults()
    {
        var result = Store.Create("Amazon UAE", "Amazon.ae", null, null, Now);

        result.IsSuccess.ShouldBeTrue();
        var store = result.Value;

        store.Id.ShouldNotBe(Guid.Empty);
        store.Name.ShouldBe("Amazon UAE");
        store.Domain.ShouldBe("amazon.ae");
        store.CountryCode.ShouldBe("AE");
        store.Currency.ShouldBe("AED");
        store.IsActive.ShouldBeTrue();
        store.CreatedAt.ShouldBe(Now);
        store.UpdatedAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_fails_when_name_is_invalid(string? invalidName)
    {
        var result = Store.Create(invalidName, "noon.com", "AE", "AED", Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_fails_when_domain_is_invalid(string? invalidDomain)
    {
        var result = Store.Create("Noon", invalidDomain, "AE", "AED", Now);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Create_throws_when_timestamp_is_not_utc()
    {
        var nonUtc = new DateTimeOffset(2026, 10, 4, 12, 0, 0, TimeSpan.FromHours(4));

        Should.Throw<ArgumentException>(() => Store.Create("Store", "store.ae", "AE", "AED", nonUtc));
    }

    [Fact]
    public void Deactivate_and_Activate_toggle_status()
    {
        var store = Store.Create("Sharaf DG", "sharafdg.com", null, null, Now).Value;

        var later = Now.AddHours(1);
        store.Deactivate(later);
        store.IsActive.ShouldBeFalse();
        store.UpdatedAt.ShouldBe(later);

        var evenLater = later.AddHours(1);
        store.Activate(evenLater);
        store.IsActive.ShouldBeTrue();
        store.UpdatedAt.ShouldBe(evenLater);
    }

    [Fact]
    public void UpdateDetails_updates_name_and_domain()
    {
        var store = Store.Create("Initial", "initial.com", null, null, Now).Value;

        var later = Now.AddMinutes(30);
        store.UpdateDetails("Updated Name", "Updated.Com", later);

        store.Name.ShouldBe("Updated Name");
        store.Domain.ShouldBe("updated.com");
        store.UpdatedAt.ShouldBe(later);
    }
}
