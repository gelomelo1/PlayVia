namespace PlayVia.Infrastructure.Authentication;

public sealed class EmailConfirmationOptions
{
    public const string SectionName = "Authentication:EmailConfirmation";

    public string FrontendBaseUrl { get; set; } = string.Empty;
}
