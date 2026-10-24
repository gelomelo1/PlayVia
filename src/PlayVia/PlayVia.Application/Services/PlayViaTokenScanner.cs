using System.Text;
using System.Text.Unicode;
using PlayVia.Application.Dtos.VersionUploads;
using PlayVia.Application.Interfaces;
using PlayVia.Application.Validations;

namespace PlayVia.Application.Services;

// Plain-text scanner for {{playvia.<name>}} tokens. It is not a template
// engine: it never evaluates, expands or interprets anything.
public sealed class PlayViaTokenScanner : IPlayViaTokenScanner
{
    private static readonly byte[] PlayViaPrefix = "playvia."u8.ToArray();

    public TokenScanResult Scan(ReadOnlySpan<byte> content)
    {
        var occurrences = new List<TokenOccurrence>();
        var malformed = new List<MalformedToken>();
        var lines = new LineTracker();

        var index = 0;
        while (index < content.Length - 1)
        {
            if (content[index] != (byte)'{' || content[index + 1] != (byte)'{')
            {
                index++;
                continue;
            }

            var open = index;
            var cursor = open + 2;
            var hasLeadingWhitespace = false;
            while (cursor < content.Length && content[cursor] is (byte)' ' or (byte)'\t')
            {
                hasLeadingWhitespace = true;
                cursor++;
            }

            if (!StartsWithIgnoreCase(content, cursor, PlayViaPrefix))
            {
                index = open + 2;
                continue;
            }

            var exactPrefix = !hasLeadingWhitespace &&
                content.Slice(cursor, PlayViaPrefix.Length).SequenceEqual(PlayViaPrefix);
            var escaped = open > 0 && content[open - 1] == (byte)PlayViaTokenSyntax.Escape;
            var (line, column) = lines.Locate(content, open);

            var nameStart = cursor + PlayViaPrefix.Length;
            var nameEnd = nameStart;
            if (nameEnd < content.Length && PlayViaTokenSyntax.IsNameStart(content[nameEnd]))
            {
                nameEnd++;
                while (nameEnd < content.Length && PlayViaTokenSyntax.IsNamePart(content[nameEnd]))
                {
                    nameEnd++;
                }
            }

            var closed = nameEnd > nameStart &&
                nameEnd + 1 < content.Length &&
                content[nameEnd] == (byte)'}' &&
                content[nameEnd + 1] == (byte)'}';

            if (escaped && exactPrefix)
            {
                // Escaped text is literal; only the escape character is consumed later.
                var identifier = closed
                    ? PlayViaTokenSyntax.Prefix + Encoding.ASCII.GetString(content[nameStart..nameEnd])
                    : string.Empty;
                var length = closed ? nameEnd + 2 - open : nameStart - open;
                occurrences.Add(new TokenOccurrence(identifier, open, length, line, column, true));
                index = closed ? nameEnd + 2 : nameStart;
                continue;
            }

            if (!exactPrefix)
            {
                malformed.Add(new MalformedToken(
                    "A PlayVia token must be written exactly as {{playvia.<name>}} without whitespace or different letter case.",
                    open,
                    line,
                    column));
                index = nameStart;
                continue;
            }

            if (!closed)
            {
                malformed.Add(new MalformedToken(
                    "The token identifier must start with a letter, contain only letters, digits, '_' or '-', and be closed by '}}'.",
                    open,
                    line,
                    column));
                index = nameStart;
                continue;
            }

            var tokenId = PlayViaTokenSyntax.Prefix +
                Encoding.ASCII.GetString(content[nameStart..nameEnd]);
            if (tokenId.Length > PlayViaTokenSyntax.MaxIdentifierLength)
            {
                malformed.Add(new MalformedToken(
                    "The token identifier is too long.", open, line, column));
            }
            else
            {
                occurrences.Add(new TokenOccurrence(
                    tokenId, open, nameEnd + 2 - open, line, column, false));
            }

            index = nameEnd + 2;
        }

        var isText = occurrences.Count == 0 && malformed.Count == 0 || IsSupportedText(content);
        return new TokenScanResult(occurrences, malformed, isText);
    }

    private static bool IsSupportedText(ReadOnlySpan<byte> content) =>
        content.IndexOf((byte)0) < 0 && Utf8.IsValid(content);

    private static bool StartsWithIgnoreCase(
        ReadOnlySpan<byte> content,
        int start,
        byte[] prefix)
    {
        if (start + prefix.Length > content.Length)
        {
            return false;
        }

        for (var i = 0; i < prefix.Length; i++)
        {
            var value = content[start + i];
            if (value is >= (byte)'A' and <= (byte)'Z')
            {
                value = (byte)(value + 32);
            }

            if (value != prefix[i])
            {
                return false;
            }
        }

        return true;
    }

    // Computes 1-based line/column positions with forward-only scanning.
    private struct LineTracker
    {
        private int position;
        private int line;
        private int lineStart;

        public (int Line, int Column) Locate(ReadOnlySpan<byte> content, int offset)
        {
            if (line == 0)
            {
                line = 1;
            }

            for (; position < offset; position++)
            {
                if (content[position] == (byte)'\n')
                {
                    line++;
                    lineStart = position + 1;
                }
            }

            var column = 1;
            for (var i = lineStart; i < offset; i++)
            {
                if ((content[i] & 0xC0) != 0x80)
                {
                    column++;
                }
            }

            return (line, column);
        }
    }
}
