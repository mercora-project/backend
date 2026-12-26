using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class CanonicalProductIdentifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_normalizes_value_and_brand()
    {
        var productId = Guid.NewGuid();
        var result = CanonicalProductIdentifier.Create(
            productId,
            ProductIdentifierType.Mpn,
            "  mywv3-ch / a ",
            " Apple ",
            Now);

        result.IsSuccess.ShouldBeTrue();
        var identifier = result.Value;

        identifier.CanonicalProductId.ShouldBe(productId);
        identifier.IdentifierType.ShouldBe(ProductIdentifierType.Mpn);
        identifier.Value.ShouldBe("mywv3-ch / a");
        identifier.NormalizedValue.ShouldBe("MYWV3CH/A");
        identifier.NormalizedBrand.ShouldBe("apple");
    }

    [Fact]
    public void ReassignTo_updates_canonical_product_id()
    {
        var identifier = CanonicalProductIdentifier.Create(
            Guid.NewGuid(),
            ProductIdentifierType.Gtin,
            "0195949826315",
            "Apple",
            Now).Value;
        var newId = Guid.NewGuid();

        identifier.ReassignTo(newId);

        identifier.CanonicalProductId.ShouldBe(newId);
    }
}
