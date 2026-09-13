using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;

namespace Mercora.Application.Users.LoginUser;

public sealed class LoginUserHandler(
    IValidator<LoginUserCommand> validator,
    IUserRepository users,
    IPasswordHasher passwordHasher,
    ITokenProvider tokenProvider)
{
    public async Task<Result<LoginUserResponse>> HandleAsync(
        LoginUserCommand command,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);

        if (!validation.IsValid)
        {
            var messages = string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage));

            return Result.Fail<LoginUserResponse>(Error.Invalid(messages));
        }

        var email = User.NormalizeEmail(command.Email!);
        var user = await users.GetByEmailAsync(email, cancellationToken);

        if (user is null)
        {
            return Result.Fail<LoginUserResponse>(Error.NotFound("User not found."));
        }

        if (!passwordHasher.Verify(command.Password!, user.PasswordHash))
        {
            return Result.Fail<LoginUserResponse>(Error.Unauthorized("Invalid credentials."));
        }

        var token = tokenProvider.Create(user);

        return Result.Ok(new LoginUserResponse(
            token,
            user.Id,
            user.Email,
            user.DisplayName)
            );
    }
}
