using FluentValidation;

namespace Mercora.Application.Users.RegisterUser;

public sealed class RegisterUserValidator : AbstractValidator<RegisterUserCommand>
{
    public RegisterUserValidator()
    {
        RuleFor(c => c.Email)
            .NotEmpty()
            .MaximumLength(320)
            .EmailAddress();

        RuleFor(c => c.DisplayName)
            .MaximumLength(200);

        RuleFor(c => c.Password)
            .NotEmpty()
            .MinimumLength(12)
            .MaximumLength(256);
    }
}
