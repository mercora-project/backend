using System.Text.Json;

namespace Mercora.Application.Catalog;

public sealed record ExtractedListingAttributes(
    string? EanOrUpc,
    string? Model,
    string? Mpn,
    string? CategoryPath,
    string SanitizedCanonicalSpecsJson);

public static class ListingAttributeExtractor
{
    private static readonly string[] AllowedCanonicalKeys =
    [
        "specs",
        "variant_dimensions",
        "images",
        "feature_bullets",
        "model_name",
        "condition",
        "name_ar"
    ];

    private static readonly HashSet<string> AllowedCanonicalKeySet = new(AllowedCanonicalKeys, StringComparer.Ordinal);

    public static ExtractedListingAttributes Extract(string? rawAttributesJson)
    {
        if (string.IsNullOrWhiteSpace(rawAttributesJson))
        {
            return new ExtractedListingAttributes(null, null, null, null, "{}");
        }

        try
        {
            using var doc = JsonDocument.Parse(rawAttributesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new ExtractedListingAttributes(null, null, null, null, "{}");
            }

            var root = doc.RootElement;
            var eanOrUpc = ReadNonEmptyString(root, "ean_or_upc") ?? ReadNonEmptyString(root, "gtin");
            var model = ReadNonEmptyString(root, "model_number") ?? ReadNonEmptyString(root, "model_name");
            var mpn = ReadNonEmptyString(root, "mpn");
            var categoryPath = ReadNonEmptyString(root, "category_path");
            var sanitizedSpecs = BuildSanitizedSpecsJson(root);

            return new ExtractedListingAttributes(eanOrUpc, model, mpn, categoryPath, sanitizedSpecs);
        }
        catch (JsonException)
        {
            return new ExtractedListingAttributes(null, null, null, null, "{}");
        }
    }

    private static string? ReadNonEmptyString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var value = prop.GetString()?.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string BuildSanitizedSpecsJson(JsonElement root)
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        var written = false;
        writer.WriteStartObject();

        foreach (var property in root.EnumerateObject())
        {
            if (!AllowedCanonicalKeySet.Contains(property.Name))
            {
                continue;
            }

            if (property.Value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            property.WriteTo(writer);
            written = true;
        }

        writer.WriteEndObject();
        writer.Flush();

        return written ? System.Text.Encoding.UTF8.GetString(stream.ToArray()) : "{}";
    }
}
