namespace Mercora.Application.Users.RegisterUser;

public sealed record RegisterUserResponse(
    long Id,
    string Email,
    string? DisplayName,
    DateTimeOffset CreatedAt);
