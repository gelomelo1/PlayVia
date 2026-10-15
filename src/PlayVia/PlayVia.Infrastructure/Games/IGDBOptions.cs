namespace PlayVia.Infrastructure.Games;

public sealed class IGDBOptions
{
    public const string SectionName = "IGDB";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}
