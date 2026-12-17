using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class ApiKey : Entity<Guid>
{
    private ApiKey()
    {
    }

    private ApiKey(
        Guid id,
        Guid organizationId,
        string keyPrefix,
        string hashedSecret,
        string name,
        DateTimeOffset? expiresAt,
        DateTimeOffset now)
    {
        Id = id;
        OrganizationId = organizationId;
        KeyPrefix = keyPrefix;
        HashedSecret = hashedSecret;
        Name = name;
        IsActive = true;
        ExpiresAt = expiresAt.HasValue ? RequireUtc(expiresAt.Value) : null;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid OrganizationId { get; private set; }

    public string KeyPrefix { get; private set; } = null!;

    public string HashedSecret { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public DateTimeOffset? LastUsedAt { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<ApiKey> Create(
        Guid organizationId,
        string? keyPrefix,
        string? hashedSecret,
        string? name,
        DateTimeOffset? expiresAt,
        DateTimeOffset now)
    {
        if (organizationId == Guid.Empty)
        {
            return Result.Fail<ApiKey>(Error.Invalid("Organization ID is required."));
        }

        if (string.IsNullOrWhiteSpace(keyPrefix))
        {
            return Result.Fail<ApiKey>(Error.Invalid("Key prefix is required."));
        }

        if (string.IsNullOrWhiteSpace(hashedSecret))
        {
            return Result.Fail<ApiKey>(Error.Invalid("Hashed secret is required."));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Result.Fail<ApiKey>(Error.Invalid("API key name is required."));
        }

        if (expiresAt.HasValue && expiresAt.Value <= now)
        {
            return Result.Fail<ApiKey>(Error.Invalid("Expiration date must be in the future."));
        }

        return Result.Ok(new ApiKey(
            Guid.NewGuid(),
            organizationId,
            keyPrefix.Trim(),
            hashedSecret.Trim(),
            name.Trim(),
            expiresAt,
            RequireUtc(now)));
    }

    public void RecordUsage(DateTimeOffset now)
    {
        LastUsedAt = RequireUtc(now);
        Touch(now);
    }

    public void Revoke(DateTimeOffset now)
    {
        IsActive = false;
        Touch(now);
    }

    public bool IsValid(DateTimeOffset now)
    {
        if (!IsActive)
        {
            return false;
        }

        if (ExpiresAt.HasValue && ExpiresAt.Value <= now)
        {
            return false;
        }

        return true;
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = RequireUtc(now);

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
