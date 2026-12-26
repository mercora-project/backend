using Mercora.Application.Catalog;
using Shouldly;

namespace Mercora.Application.Tests.Catalog;

public class ListingAttributeExtractorTests
{
    [Fact]
    public void Extract_uses_gtin_fallback_and_strips_store_only_keys()
    {
        var json = """
            {
              "gtin": "0195949826315",
              "model_number": "MYWV3",
              "model_name": "iPhone 16 Pro Max",
              "item_number": "JUMBO-ERP-999",
              "category_path": "Electronics > Smartphones",
              "object_id": "algolia-123",
              "stock_qty": 42,
              "offers_count": 3,
              "price_source": "algolia",
              "is_first_party": true,
              "is_marketplace": false,
              "discount_percent": 10.5,
              "specs": { "storage": "256GB" },
              "variant_dimensions": { "color": "Black" },
              "images": [ "https://img.example/1.jpg" ],
              "name_ar": "آيفون 16 برو ماكس"
            }
            """;

        var extracted = ListingAttributeExtractor.Extract(json);

        extracted.EanOrUpc.ShouldBe("0195949826315");
        extracted.Model.ShouldBe("MYWV3");
        extracted.Mpn.ShouldBeNull();
        extracted.CategoryPath.ShouldBe("Electronics > Smartphones");

        extracted.SanitizedCanonicalSpecsJson.ShouldContain("\"specs\"");
        extracted.SanitizedCanonicalSpecsJson.ShouldContain("\"variant_dimensions\"");
        extracted.SanitizedCanonicalSpecsJson.ShouldContain("\"images\"");
        extracted.SanitizedCanonicalSpecsJson.ShouldContain("\"name_ar\"");
        extracted.SanitizedCanonicalSpecsJson.ShouldNotContain("object_id");
        extracted.SanitizedCanonicalSpecsJson.ShouldNotContain("stock_qty");
        extracted.SanitizedCanonicalSpecsJson.ShouldNotContain("offers_count");
        extracted.SanitizedCanonicalSpecsJson.ShouldNotContain("item_number");
        extracted.SanitizedCanonicalSpecsJson.ShouldNotContain("price_source");
        extracted.SanitizedCanonicalSpecsJson.ShouldNotContain("is_first_party");
        extracted.SanitizedCanonicalSpecsJson.ShouldNotContain("discount_percent");
    }

    [Fact]
    public void Extract_prefers_ean_or_upc_over_gtin_and_falls_back_model_name()
    {
        var json = """
            {
              "ean_or_upc": "1234567890123",
              "gtin": "9999999999999",
              "model_name": "Galaxy S25",
              "mpn": "SM-S931B"
            }
            """;

        var extracted = ListingAttributeExtractor.Extract(json);

        extracted.EanOrUpc.ShouldBe("1234567890123");
        extracted.Model.ShouldBe("Galaxy S25");
        extracted.Mpn.ShouldBe("SM-S931B");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{invalid-json")]
    public void Extract_returns_empty_defaults_for_missing_or_invalid_json(string? rawJson)
    {
        var extracted = ListingAttributeExtractor.Extract(rawJson);

        extracted.EanOrUpc.ShouldBeNull();
        extracted.Model.ShouldBeNull();
        extracted.Mpn.ShouldBeNull();
        extracted.CategoryPath.ShouldBeNull();
        extracted.SanitizedCanonicalSpecsJson.ShouldBe("{}");
    }
}
