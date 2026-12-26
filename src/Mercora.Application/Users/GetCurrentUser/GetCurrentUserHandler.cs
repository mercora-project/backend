using Mercora.Application.Abstractions;
using Mercora.Domain.Common;

namespace Mercora.Application.Users.GetCurrentUser;

public sealed class GetCurrentUserHandler(IUserRepository users)
{
    public async Task<Result<GetCurrentUserResponse>> HandleAsync(
        GetCurrentUserQuery query,
        CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(query.UserId, cancellationToken);

        if (user is null)
        {
            return Result.Fail<GetCurrentUserResponse>(Error.NotFound("User"));
        }

        return Result.Ok(new GetCurrentUserResponse(
            user.Id,
            user.Email,
            user.DisplayName,
            user.CreatedAt,
            user.OrganizationId,
            user.Role.ToString()));
    }
}
