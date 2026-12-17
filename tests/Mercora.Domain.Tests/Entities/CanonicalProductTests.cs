using Mercora.Domain.Entities;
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
    }

    [Fact]
    public void UpdateNormalizedSpecs_replaces_specs()
    {
        var product = CanonicalProduct.Create(
            "SKU-1", "Title", "Brand", null, null, null, null, null, Now).Value;

        product.UpdateNormalizedSpecs("{\"color\": \"Desert Titanium\"}", Now.AddMinutes(1));

        product.NormalizedSpecsJson.ShouldBe("{\"color\": \"Desert Titanium\"}");
    }
}
