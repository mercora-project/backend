using System.Security.Cryptography;
using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;

namespace Mercora.Application.Users.ForgotPassword;

public sealed class ForgotPasswordHandler(
    IValidator<ForgotPasswordCommand> validator,
    IUserRepository users,
    IPasswordResetTokenRepository tokens,
    IEmailService emailService,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);

    public async Task<Result> HandleAsync(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);

        if (!validation.IsValid)
        {
            var messages = string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage));

            return Result.Fail(Error.Invalid(messages));
        }

        var email = User.NormalizeEmail(command.Email!);
        var user = await users.GetByEmailAsync(email, cancellationToken);

        if (user is null)
        {
            // Avoid account enumeration: always return Ok even if user not found
            return Result.Ok();
        }

        var now = timeProvider.GetUtcNow();
        var rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var expiresAt = now.Add(TokenLifetime);

        var tokenResult = PasswordResetToken.Create(user.Id, rawToken, expiresAt, now);

        if (tokenResult.IsFailure)
        {
            return Result.Fail(tokenResult.Error);
        }

        await tokens.AddAsync(tokenResult.Value, cancellationToken);
        await tokens.SaveChangesAsync(cancellationToken);

        var emailMessage = new EmailMessage(
            user.Email,
            "Reset your Mercora password",
            $"Hello {user.DisplayName ?? "there"},\n\nYou requested a password reset. Use the following token to reset your password:\n\n{rawToken}\n\nThis token will expire in 1 hour.",
            IsHtml: false);

        await emailService.SendAsync(emailMessage, cancellationToken);

        return Result.Ok();
    }
}
