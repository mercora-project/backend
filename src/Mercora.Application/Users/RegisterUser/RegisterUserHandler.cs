using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;

namespace Mercora.Application.Users.RegisterUser;

public sealed class RegisterUserHandler(
    IValidator<RegisterUserCommand> validator,
    IUserRepository users,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider)
{
    public async Task<Result<RegisterUserResponse>> HandleAsync(
        RegisterUserCommand command,
        CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);

        if (!validation.IsValid)
        {
            var messages = string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage));

            return Result.Fail<RegisterUserResponse>(Error.Invalid(messages));
        }

        var email = User.NormalizeEmail(command.Email!);

        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return Result.Fail<RegisterUserResponse>(Error.Conflict("Email is already registered."));
        }

        var creation = User.Create(
            email,
            command.DisplayName,
            passwordHasher.Hash(command.Password!),
            timeProvider.GetUtcNow());

        if (creation.IsFailure)
        {
            return Result.Fail<RegisterUserResponse>(creation.Error);
        }

        var user = creation.Value;
        var persistence = await users.AddAsync(user, cancellationToken);

        if (persistence.IsFailure)
        {
            return Result.Fail<RegisterUserResponse>(persistence.Error);
        }

        return Result.Ok(new RegisterUserResponse(
            user.Id,
            user.Email,
            user.DisplayName,
            user.CreatedAt));
    }
}
