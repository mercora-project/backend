namespace Mercora.Domain.Common;

public readonly record struct Error(string Code, string Message)
{
    public static readonly Error None = new(string.Empty, string.Empty);

    public static Error NotFound(string what) => new(ErrorCodes.NotFound, $"{what} was not found.");
    public static Error Conflict(string message) => new(ErrorCodes.Conflict, message);
    public static Error Invalid(string message) => new(ErrorCodes.Invalid, message);
    public static Error Unavailable(string message) => new(ErrorCodes.Unavailable, message);
    public static Error Unauthorized(string message) => new(ErrorCodes.Unauthorized, message);
}
