using System.IO.Compression;
using System.Text;

namespace PlayVia.Tests;

internal static class ZipBuilder
{
    public const string Compose =
        """
        services:
          game:
            image: example/game:1
            environment:
              SERVER_NAME: "{{playvia.server-name}}"
              MAX_PLAYERS: "{{playvia.max-players}}"
        """;

    public static MemoryStream Create(params (string Path, byte[] Content)[] entries) =>
        Create(entries.Select(entry => (entry.Path, entry.Content, (int?)null)).ToArray());

    public static MemoryStream Create(params (string Path, byte[] Content, int? ExternalAttributes)[] entries)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content, attributes) in entries)
            {
                var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                if (attributes is { } value)
                {
                    entry.ExternalAttributes = value;
                }

                using var target = entry.Open();
                target.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    public static MemoryStream Create(params (string Path, string Content)[] entries) =>
        Create(entries.Select(entry => (entry.Path, Encoding.UTF8.GetBytes(entry.Content))).ToArray());

    public static MemoryStream WithCompose(params (string Path, string Content)[] others) =>
        Create([("docker-compose.yml", Compose), .. others]);
}
