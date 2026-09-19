namespace Mercora.Infrastructure.Email;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string FromEmail { get; set; } = "noreply@mercora.com";

    public string FromName { get; set; } = "Mercora";

    public bool EnableSsl { get; set; } = true;
}
