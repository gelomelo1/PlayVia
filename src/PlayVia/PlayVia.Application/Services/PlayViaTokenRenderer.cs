using System.Text;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

public sealed class PlayViaTokenRenderer : IPlayViaTokenRenderer
{
    private const int EscapedLiteralPrefixLength = 10; // "{{playvia."

    public RenderedFile Render(
        ReadOnlySpan<byte> content,
        TokenScanResult scan,
        IReadOnlyDictionary<string, string> tokenValues)
    {
        var output = new ArrayBufferWriter(content.Length);
        var protectedRanges = new List<(int Start, int Length)>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var position = 0;

        foreach (var occurrence in scan.Occurrences.OrderBy(item => item.Offset))
        {
            if (occurrence.IsEscaped)
            {
                // Drop exactly the one escape character; the literal text is kept
                // and shielded from the unresolved-token check.
                var escapeIndex = occurrence.Offset - 1;
                output.Write(content[position..escapeIndex]);
                var literalLength = occurrence.Length > 0
                    ? occurrence.Length
                    : EscapedLiteralPrefixLength;
                protectedRanges.Add((output.Length, literalLength));
                output.Write(content.Slice(occurrence.Offset, literalLength));
                position = occurrence.Offset + literalLength;
                continue;
            }

            if (!tokenValues.TryGetValue(occurrence.Identifier, out var value))
            {
                throw new InvalidOperationException(
                    $"No value was resolved for token '{occurrence.Identifier}'.");
            }

            output.Write(content[position..occurrence.Offset]);
            var valueBytes = Encoding.UTF8.GetBytes(value);
            protectedRanges.Add((output.Length, valueBytes.Length));
            output.Write(valueBytes);
            position = occurrence.Offset + occurrence.Length;
            counts[occurrence.Identifier] = counts.GetValueOrDefault(occurrence.Identifier) + 1;
        }

        output.Write(content[position..]);
        return new RenderedFile(output.ToArray(), protectedRanges, counts);
    }

    private sealed class ArrayBufferWriter(int capacity)
    {
        private byte[] buffer = new byte[Math.Max(capacity, 16)];

        public int Length { get; private set; }

        public void Write(ReadOnlySpan<byte> data)
        {
            if (Length + data.Length > buffer.Length)
            {
                Array.Resize(ref buffer, Math.Max(buffer.Length * 2, Length + data.Length));
            }

            data.CopyTo(buffer.AsSpan(Length));
            Length += data.Length;
        }

        public byte[] ToArray() => buffer.AsSpan(0, Length).ToArray();
    }
}
