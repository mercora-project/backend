using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Domain.Entities;

public sealed class CanonicalProduct : Entity<Guid>
{
    private CanonicalProduct()
    {
    }

    private CanonicalProduct(
        Guid id,
        string masterSku,
        string title,
        string? brand,
        string? model,
        string? eanOrUpc,
        string? mpn,
        string? categoryPath,
        string normalizedSpecsJson,
        DateTimeOffset now)
    {
        Id = id;
        MasterSku = masterSku;
        Title = title;
        Brand = brand;
        Model = model;
        EanOrUpc = eanOrUpc;
        Mpn = mpn;
        CategoryPath = categoryPath;
        NormalizedSpecsJson = normalizedSpecsJson;
        Status = CanonicalProductStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string MasterSku { get; private set; } = null!;

    public string Title { get; private set; } = null!;

    public string? Brand { get; private set; }

    public string? Model { get; private set; }

    public string? EanOrUpc { get; private set; }

    public string? Mpn { get; private set; }

    public string? CategoryPath { get; private set; }

    public string NormalizedSpecsJson { get; private set; } = "{}";

    public CanonicalProductStatus Status { get; private set; } = CanonicalProductStatus.Active;

    public Guid? MergedIntoId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<CanonicalProduct> Create(
        string? masterSku,
        string? title,
        string? brand,
        string? model,
        string? eanOrUpc,
        string? mpn,
        string? categoryPath,
        string? normalizedSpecsJson,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(masterSku))
        {
            return Result.Fail<CanonicalProduct>(Error.Invalid("Master SKU is required."));
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return Result.Fail<CanonicalProduct>(Error.Invalid("Title is required."));
        }

        return Result.Ok(new CanonicalProduct(
            Guid.NewGuid(),
            masterSku.Trim().ToUpperInvariant(),
            title.Trim(),
            NormalizeOptional(brand),
            NormalizeOptional(model),
            NormalizeOptional(eanOrUpc),
            NormalizeOptional(mpn),
            NormalizeOptional(categoryPath),
            string.IsNullOrWhiteSpace(normalizedSpecsJson) ? "{}" : normalizedSpecsJson.Trim(),
            RequireUtc(now)));
    }

    public void UpdateDetails(
        string title,
        string? brand,
        string? model,
        string? categoryPath,
        DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            Title = title.Trim();
        }

        Brand = NormalizeOptional(brand) ?? Brand;
        Model = NormalizeOptional(model) ?? Model;
        CategoryPath = NormalizeOptional(categoryPath) ?? CategoryPath;
        Touch(now);
    }

    public void AssignIdentifiers(string? eanOrUpc, string? mpn, DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(eanOrUpc))
        {
            EanOrUpc = eanOrUpc.Trim();
        }

        if (!string.IsNullOrWhiteSpace(mpn))
        {
            Mpn = mpn.Trim();
        }

        Touch(now);
    }

    public void UpdateNormalizedSpecs(string normalizedSpecsJson, DateTimeOffset now)
    {
        NormalizedSpecsJson = string.IsNullOrWhiteSpace(normalizedSpecsJson) ? "{}" : normalizedSpecsJson.Trim();
        Touch(now);
    }

    public void MarkMergedInto(Guid targetCanonicalProductId, DateTimeOffset now)
    {
        if (targetCanonicalProductId == Guid.Empty)
        {
            throw new ArgumentException("Target canonical product ID cannot be empty.", nameof(targetCanonicalProductId));
        }

        if (targetCanonicalProductId == Id)
        {
            throw new InvalidOperationException("A canonical product cannot be merged into itself.");
        }

        Status = CanonicalProductStatus.Merged;
        MergedIntoId = targetCanonicalProductId;
        Touch(now);
    }

    public void Archive(DateTimeOffset now)
    {
        Status = CanonicalProductStatus.Archived;
        Touch(now);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = RequireUtc(now);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
