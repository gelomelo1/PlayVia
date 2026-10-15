namespace PlayVia.Infrastructure.Authentication;

public sealed class SmtpEmailOptions
{
    public const string SectionName = "Email:Smtp";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = "PlayVia";

    public bool UseSsl { get; set; }

    public bool CheckCertificateRevocation { get; set; } = true;
}
