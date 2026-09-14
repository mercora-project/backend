using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;

namespace Mercora.Application.Users.ResetPassword;

public sealed class ResetPasswordHandler(
    IValidator<ResetPasswordCommand> validator,
    IPasswordResetTokenRepository tokens,
    IUserRepository users,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider)
{
    public async Task<Result> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);

        if (!validation.IsValid)
        {
            var messages = string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage));

            return Result.Fail(Error.Invalid(messages));
        }

        var now = timeProvider.GetUtcNow();
        var token = await tokens.GetByTokenAsync(command.Token!, cancellationToken);

        if (token is null || token.IsUsed || token.ExpiresAt <= now)
        {
            return Result.Fail(Error.Invalid("Invalid or expired token."));
        }

        var user = await users.GetByIdAsync(token.UserId, cancellationToken);

        if (user is null)
        {
            return Result.Fail(Error.NotFound("User"));
        }

        user.SetPasswordHash(passwordHasher.Hash(command.NewPassword!), now);
        token.MarkAsUsed(now);
        await tokens.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }
}