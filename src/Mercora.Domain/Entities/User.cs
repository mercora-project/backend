using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class User : Entity
{
    private User()
    {
    }

    private User(string email, string? displayName, string passwordHash, DateTimeOffset now)
    {
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        IsActive = true;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Email { get; private set; } = null!;

    public string? DisplayName { get; private set; }

    public string PasswordHash { get; private set; } = null!;

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<User> Create(string? email, string? displayName, string? passwordHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return Result.Fail<User>(Error.Invalid("Email is required."));
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            return Result.Fail<User>(Error.Invalid("Password hash is required."));
        }

        return Result.Ok(new User(
            NormalizeEmail(email),
            NormalizeDisplayName(displayName),
            passwordHash,
            RequireUtc(now)));
    }

    public void ChangeDisplayName(string? displayName, DateTimeOffset now)
    {
        DisplayName = NormalizeDisplayName(displayName);
        Touch(now);
    }

    public void SetPasswordHash(string passwordHash, DateTimeOffset now)
    {
        PasswordHash = passwordHash;
        Touch(now);
    }

    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        Touch(now);
    }

    public void Activate(DateTimeOffset now)
    {
        IsActive = true;
        Touch(now);
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private void Touch(DateTimeOffset now) => UpdatedAt = RequireUtc(now);

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));

    private static string? NormalizeDisplayName(string? displayName)
        => string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
}
