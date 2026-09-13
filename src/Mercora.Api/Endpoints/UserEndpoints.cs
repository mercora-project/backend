using Mercora.Api.Extensions;
using Mercora.Application.Users.LoginUser;
using Mercora.Application.Users.RegisterUser;

namespace Mercora.Api.Endpoints;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/users").WithTags("Users");

        group.MapPost("/", RegisterAsync);
        group.MapPost("/login", LoginAsync);
    }

    private static async Task<IResult> RegisterAsync(
        RegisterUserCommand command,
        RegisterUserHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(command, cancellationToken);

        return result.IsSuccess
            ? TypedResults.Created($"/users/{result.Value.Id}", result.Value)
            : result.Error.ToResult();
    }

    private static async Task<IResult> LoginAsync(
        LoginUserCommand command,
        LoginUserHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(command, cancellationToken);

        return result.IsSuccess
            ? TypedResults.Ok(result.Value)
            : result.Error.ToResult();
    }
}
