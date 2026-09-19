namespace Mercora.Application.Users.GetCurrentUser;

public sealed record GetCurrentUserResponse(
    long Id,
    string Email,
    string? DisplayName,
    DateTimeOffset CreatedAt
);