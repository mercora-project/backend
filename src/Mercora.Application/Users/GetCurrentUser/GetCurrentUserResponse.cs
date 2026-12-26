namespace Mercora.Application.Users.GetCurrentUser;

public sealed record GetCurrentUserResponse(
    long Id,
    string Email,
    string? DisplayName,
    DateTimeOffset CreatedAt,
    Guid? OrganizationId = null,
    string Role = "Member");
