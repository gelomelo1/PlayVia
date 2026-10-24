using PlayVia.Domain.Entities;

namespace PlayVia.Tests;

internal static class TestVersionFiles
{
    // A minimal file mapping, which marks a version as having deployable content.
    public static List<ServerDefinitionVersionFile> Single()
    {
        var sha256 = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        return
        [
            new ServerDefinitionVersionFile
            {
                Path = "docker-compose.yml",
                Artifact = new Artifact
                {
                    Sha256 = sha256,
                    StorageKey = $"sha256/{sha256[..2]}/{sha256}",
                    SizeBytes = 1
                }
            }
        ];
    }
}
