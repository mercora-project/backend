using Mercora.Domain.Common;
using Mercora.Domain.Enums;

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
        Role = UserRole.Member;
        IsActive = true;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public string Email { get; private set; } = null!;

    public string? DisplayName { get; private set; }

    public string PasswordHash { get; private set; } = null!;

    public Guid? OrganizationId { get; private set; }

    public UserRole Role { get; private set; } = UserRole.Member;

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

    public void AssignToOrganization(Guid organizationId, UserRole role, DateTimeOffset now)
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Organization ID cannot be empty.", nameof(organizationId));
        }

        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Invalid user role.");
        }

        OrganizationId = organizationId;
        Role = role;
        Touch(now);
    }

    public void SetRole(UserRole role, DateTimeOffset now)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Invalid user role.");
        }

        Role = role;
        Touch(now);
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
