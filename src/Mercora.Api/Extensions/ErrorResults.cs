using Mercora.Domain.Common;

namespace Mercora.Api.Extensions;

public static class ErrorResults
{
    public static IResult ToResult(this Error error) => error.Code switch
    {
        ErrorCodes.Invalid => TypedResults.Problem(
            error.Message, statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
        ErrorCodes.NotFound => TypedResults.Problem(
            error.Message, statusCode: StatusCodes.Status404NotFound, title: "Not found"),
        ErrorCodes.Conflict => TypedResults.Problem(
            error.Message, statusCode: StatusCodes.Status409Conflict, title: "Conflict"),
        ErrorCodes.Unavailable => TypedResults.Problem(
            error.Message, statusCode: StatusCodes.Status503ServiceUnavailable, title: "Unavailable"),
        ErrorCodes.Unauthorized => TypedResults.Problem(
            error.Message, statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized"),
        _ => TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError),
    };
}
