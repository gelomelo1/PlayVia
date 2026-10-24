namespace PlayVia.Application.Dtos.VersionUploads;

public static class PackageConventions
{
    // The required, root-level Compose file of every package.
    public const string ComposeFileName = "docker-compose.yml";
    public const string ValidationPurpose = "validation";
    public const string RenderedPurpose = "rendered";
    public const string ExtractedPurpose = "extracted";
}
