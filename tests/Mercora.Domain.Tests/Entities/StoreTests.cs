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

    [Fact]
    public void Create_sets_default_crawler_key_and_schedule()
    {
        var store = Store.Create("Jarir Bookstore", "www.jarir.com", "SA", "SAR", Now).Value;

        store.CrawlerKey.ShouldBe("jarir bookstore");
        store.DiscoveryIntervalHours.ShouldBe(168);
        store.RefreshIntervalMinutes.ShouldBe(30);
        store.LastDiscoveryTriggeredAt.ShouldBeNull();
        store.LastRefreshDispatchedAt.ShouldBeNull();
    }

    [Fact]
    public void CreateWithId_sets_deterministic_id_and_normalized_fields()
    {
        var id = Guid.Parse("9ce7bf7a-122c-5452-b402-32e1be724a50");
        var store = Store.CreateWithId(id, "HyperMax", "WWW.HYPERMAX.COM.OM", "om", "omr", "CARREFOUR", Now);

        store.Id.ShouldBe(id);
        store.Domain.ShouldBe("www.hypermax.com.om");
        store.CountryCode.ShouldBe("OM");
        store.Currency.ShouldBe("OMR");
        store.CrawlerKey.ShouldBe("carrefour");
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(-1, 30)]
    [InlineData(168, 4)]
    [InlineData(168, 181)]
    public void UpdateSchedule_fails_for_out_of_range_values(int discoveryHours, int refreshMinutes)
    {
        var store = Store.Create("Amazon", "www.amazon.ae", "AE", "AED", Now, crawlerKey: "amazon").Value;

        var result = store.UpdateSchedule(discoveryHours, refreshMinutes, Now.AddMinutes(5));

        result.IsFailure.ShouldBeTrue();
        store.DiscoveryIntervalHours.ShouldBe(168);
        store.RefreshIntervalMinutes.ShouldBe(30);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(24, 60)]
    [InlineData(168, 180)]
    public void UpdateSchedule_succeeds_for_valid_range(int discoveryHours, int refreshMinutes)
    {
        var store = Store.Create("Amazon", "www.amazon.ae", "AE", "AED", Now, crawlerKey: "amazon").Value;
        var later = Now.AddMinutes(10);

        var result = store.UpdateSchedule(discoveryHours, refreshMinutes, later);

        result.IsSuccess.ShouldBeTrue();
        store.DiscoveryIntervalHours.ShouldBe(discoveryHours);
        store.RefreshIntervalMinutes.ShouldBe(refreshMinutes);
        store.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void MarkDiscoveryTriggered_and_MarkRefreshDispatched_update_timestamps()
    {
        var store = Store.Create("Noon", "www.noon.com", "AE", "AED", Now, crawlerKey: "noon").Value;
        var discoveryAt = Now.AddHours(1);
        var refreshAt = Now.AddHours(2);

        store.MarkDiscoveryTriggered(discoveryAt);
        store.LastDiscoveryTriggeredAt.ShouldBe(discoveryAt);

        store.MarkRefreshDispatched(refreshAt);
        store.LastRefreshDispatchedAt.ShouldBe(refreshAt);
        store.UpdatedAt.ShouldBe(refreshAt);
    }
}
