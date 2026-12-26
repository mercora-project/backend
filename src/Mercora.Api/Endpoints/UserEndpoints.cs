using System.Security.Claims;
using Mercora.Api.Extensions;
using Mercora.Application.Users.ForgotPassword;
using Mercora.Application.Users.GetCurrentUser;
using Mercora.Application.Users.LoginUser;
using Mercora.Application.Users.RegisterUser;
using Mercora.Application.Users.ResetPassword;

namespace Mercora.Api.Endpoints;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/users").WithTags("Users");

        group.MapPost("/", RegisterAsync).RequireRateLimiting("auth");
        group.MapGet("/me", GetMeAsync).RequireAuthorization();
        group.MapPost("/login", LoginAsync).RequireRateLimiting("auth");
        group.MapPost("/forgot-password", ForgotPasswordAsync).RequireRateLimiting("auth");
        group.MapPost("/reset-password", ResetPasswordAsync).RequireRateLimiting("auth");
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

    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordCommand command,
        ForgotPasswordHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(command, cancellationToken);

        return result.IsSuccess
            ? TypedResults.Ok()
            : result.Error.ToResult();
    }

    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordCommand command,
        ResetPasswordHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(command, cancellationToken);

        return result.IsSuccess
            ? TypedResults.Ok()
            : result.Error.ToResult();
    }

    private static async Task<IResult> GetMeAsync(
        ClaimsPrincipal claims,
        GetCurrentUserHandler handler,
        CancellationToken cancellationToken)
    {
       var userIdString = claims.FindFirstValue(ClaimTypes.NameIdentifier) ?? claims.FindFirstValue("sub");

       if (!long.TryParse(userIdString, out var userId))
       {
            return TypedResults.Unauthorized();
       }

        var result = await handler.HandleAsync(new GetCurrentUserQuery(userId), cancellationToken);

        return result.IsSuccess
            ? TypedResults.Ok(result.Value)
            : result.Error.ToResult();
    }
}
