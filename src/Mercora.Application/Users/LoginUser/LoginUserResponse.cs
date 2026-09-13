namespace Mercora.Application.Users.LoginUser;

public sealed record LoginUserResponse(
    string Token,
    long Id,
    string Email,
    string? DisplayName);
