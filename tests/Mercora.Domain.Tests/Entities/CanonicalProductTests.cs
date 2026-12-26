using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class CanonicalProductTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_initializes_master_sku_and_specs()
    {
        var result = CanonicalProduct.Create(
            "merc-apl-iph16pm-256",
            "Apple iPhone 16 Pro Max (256 GB)",
            "Apple",
            "iPhone 16 Pro Max",
            "0195949826315",
            "MYWV3CH/A",
            "Electronics > Smartphones",
            "{\"storage\": \"256GB\"}",
            Now);

        result.IsSuccess.ShouldBeTrue();
        var product = result.Value;

        product.MasterSku.ShouldBe("MERC-APL-IPH16PM-256");
        product.Title.ShouldBe("Apple iPhone 16 Pro Max (256 GB)");
        product.Brand.ShouldBe("Apple");
        product.Model.ShouldBe("iPhone 16 Pro Max");
        product.EanOrUpc.ShouldBe("0195949826315");
        product.Mpn.ShouldBe("MYWV3CH/A");
        product.NormalizedSpecsJson.ShouldBe("{\"storage\": \"256GB\"}");
        product.Status.ShouldBe(CanonicalProductStatus.Active);
        product.MergedIntoId.ShouldBeNull();
    }

    [Fact]
    public void Create_allows_null_brand()
    {
        var result = CanonicalProduct.Create(
            "MERC-UNBR-1",
            "Unbranded Cable",
            null,
            null,
            null,
            null,
            null,
            null,
            Now);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Brand.ShouldBeNull();
    }

    [Fact]
    public void UpdateNormalizedSpecs_replaces_specs()
    {
        var product = CanonicalProduct.Create(
            "SKU-1", "Title", "Brand", null, null, null, null, null, Now).Value;

        product.UpdateNormalizedSpecs("{\"color\": \"Desert Titanium\"}", Now.AddMinutes(1));

        product.NormalizedSpecsJson.ShouldBe("{\"color\": \"Desert Titanium\"}");
    }

    [Fact]
    public void MarkMergedInto_sets_merged_status_and_target_id()
    {
        var source = CanonicalProduct.Create(
            "SKU-SRC", "Source", "Brand", null, null, null, null, null, Now).Value;
        var targetId = Guid.NewGuid();
        var mergedAt = Now.AddMinutes(5);

        source.MarkMergedInto(targetId, mergedAt);

        source.Status.ShouldBe(CanonicalProductStatus.Merged);
        source.MergedIntoId.ShouldBe(targetId);
        source.UpdatedAt.ShouldBe(mergedAt);
    }

    [Fact]
    public void MarkMergedInto_throws_on_self_merge()
    {
        var product = CanonicalProduct.Create(
            "SKU-SELF", "Self", "Brand", null, null, null, null, null, Now).Value;

        Should.Throw<InvalidOperationException>(() => product.MarkMergedInto(product.Id, Now.AddMinutes(1)));
    }

    [Fact]
    public void MarkMergedInto_throws_on_empty_target_id()
    {
        var product = CanonicalProduct.Create(
            "SKU-EMPTY", "Empty", "Brand", null, null, null, null, null, Now).Value;

        Should.Throw<ArgumentException>(() => product.MarkMergedInto(Guid.Empty, Now.AddMinutes(1)));
    }

    [Fact]
    public void Archive_sets_archived_status()
    {
        var product = CanonicalProduct.Create(
            "SKU-ARCH", "Archived", "Brand", null, null, null, null, null, Now).Value;
        var later = Now.AddMinutes(10);

        product.Archive(later);

        product.Status.ShouldBe(CanonicalProductStatus.Archived);
        product.UpdatedAt.ShouldBe(later);
    }
}
