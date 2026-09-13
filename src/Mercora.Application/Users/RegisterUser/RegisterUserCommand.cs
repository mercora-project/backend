namespace Mercora.Application.Users.RegisterUser;

public sealed record RegisterUserCommand(string? Email, string? DisplayName, string? Password);
