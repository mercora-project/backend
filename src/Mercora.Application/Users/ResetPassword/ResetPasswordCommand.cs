namespace Mercora.Application.Users.ResetPassword;

public sealed record ResetPasswordCommand(string? Token, string? NewPassword);