using FluentValidation;
using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;
using Mercora.Domain.Enums;

namespace Mercora.Application.Users.RegisterUser;

public sealed class RegisterUserHandler(
    IValidator<RegisterUserCommand> validator,
    IUserRepository users,
    IOrganizationRepository organizations,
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

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var creation = User.Create(
            email,
            command.DisplayName,
            passwordHasher.Hash(command.Password!),
            now);

        if (creation.IsFailure)
        {
            return Result.Fail<RegisterUserResponse>(creation.Error);
        }

        var emailPrefix = email.Split('@')[0];
        var orgName = string.IsNullOrWhiteSpace(creation.Value.DisplayName)
            ? $"{emailPrefix}'s Workspace"
            : $"{creation.Value.DisplayName}'s Workspace";

        var orgResult = Organization.Create(
            orgName,
            email,
            initialCredits: 0,
            SubscriptionTier.Starter10K,
            now);

        if (orgResult.IsFailure)
        {
            return Result.Fail<RegisterUserResponse>(orgResult.Error);
        }

        var org = orgResult.Value;
        await organizations.AddAsync(org, cancellationToken);
        await organizations.SaveChangesAsync(cancellationToken);

        var user = creation.Value;
        user.AssignToOrganization(org.Id, UserRole.Owner, now);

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
