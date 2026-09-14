using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class PasswordResetToken : Entity
{
    private PasswordResetToken()
    {
    }

    private PasswordResetToken(long userId, string token, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        UserId = userId;
        Token = token;
        ExpiresAt = expiresAt;
        IsUsed = false;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public long UserId { get; private set; }

    public string Token { get; private set; } = null!;

    public DateTimeOffset ExpiresAt { get; private set; }

    public bool IsUsed { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<PasswordResetToken> Create(long userId, string? token, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Result.Fail<PasswordResetToken>(Error.Invalid("Token is required."));
        }

        if (expiresAt <= now)
        {
            return Result.Fail<PasswordResetToken>(Error.Invalid("Expiration date must be in the future."));
        }

        return Result.Ok(new PasswordResetToken(
            userId,
            token,
            expiresAt,
            RequireUtc(now)));
    }

    public void MarkAsUsed(DateTimeOffset now)
    {
        IsUsed = true;
        Touch(now);
    }

    private void Touch(DateTimeOffset now) => UpdatedAt = RequireUtc(now);

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}