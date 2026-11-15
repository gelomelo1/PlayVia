using System.Globalization;
using System.Text;

namespace PlayVia.Application.Services;

// Line-preserving edits of Java .properties files, for adapters of games that use them:
// only the lines of the keys involved change; comments, blank lines, order
// and every other entry stay byte-for-byte as they were. Multi-line
// (backslash-continued) values are kept intact and never edited.
public static class PropertiesFile
{
    public const string RedactedValue = Dtos.Adapters.ProtectedServerFile.RedactedValue;

    // The unescaped value of a key, or null when the key is absent.
    public static string? Read(string content, string key)
    {
        foreach (var line in Lines(content))
        {
            if (Parse(line) is { } entry && entry.Key == key)
            {
                return Unescape(entry.RawValue);
            }
        }

        return null;
    }

    // Sets one key, replacing its line in place or appending it; the line
    // ending style of the file is preserved.
    public static string Write(string content, string key, string value)
    {
        var lines = Lines(content).ToList();
        var newline = content.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var replacement = Escape(key, isKey: true) + "=" + Escape(value, isKey: false);
        var found = false;
        var builder = new StringBuilder(content.Length + replacement.Length + 2);
        foreach (var line in lines)
        {
            if (!found && Parse(line) is { } entry && entry.Key == key && !EndsWithContinuation(line.Text))
            {
                builder.Append(replacement).Append(line.Ending);
                found = true;
            }
            else
            {
                builder.Append(line.Text).Append(line.Ending);
            }
        }

        if (!found)
        {
            if (builder.Length > 0 && !content.EndsWith('\n'))
            {
                builder.Append(newline);
            }

            builder.Append(replacement).Append(newline);
        }

        return builder.ToString();
    }

    // Replaces the values of the given keys with a placeholder.
    public static string Redact(string content, IReadOnlyCollection<string> keys) =>
        Transform(content, keys, (entry, _) => entry.Separator + RedactedValue);

    // Puts the stored values back where an edited text still has the
    // placeholder, so saving a redacted file never overwrites a secret.
    public static string Restore(string edited, string stored, IReadOnlyCollection<string> keys) =>
        Transform(edited, keys, (entry, key) => Unescape(entry.RawValue) == RedactedValue
            ? entry.Separator + Escape(Read(stored, key) ?? string.Empty, isKey: false)
            : null);

    private static string Transform(
        string content,
        IReadOnlyCollection<string> keys,
        Func<Entry, string, string?> replace)
    {
        var builder = new StringBuilder(content.Length);
        foreach (var line in Lines(content))
        {
            if (Parse(line) is { } entry && keys.Contains(entry.Key) && !EndsWithContinuation(line.Text) &&
                replace(entry, entry.Key) is { } value)
            {
                builder.Append(line.Text[..entry.ValueStart]).Append(value).Append(line.Ending);
            }
            else
            {
                builder.Append(line.Text).Append(line.Ending);
            }
        }

        return builder.ToString();
    }

    private readonly record struct Line(string Text, string Ending, bool Continues);

    // RawValue starts after the separator; Separator is the text between the
    // key and the value (for example "=" or " : ").
    private sealed record Entry(string Key, string Separator, int ValueStart, string RawValue);

    private static IEnumerable<Line> Lines(string content)
    {
        var start = 0;
        var continuing = false;
        while (start < content.Length)
        {
            var end = content.IndexOf('\n', start);
            var text = end < 0 ? content[start..] : content[start..end];
            var ending = end < 0 ? string.Empty : "\n";
            if (text.EndsWith('\r'))
            {
                text = text[..^1];
                ending = "\r" + ending;
            }

                    // A continuation line belongs to the previous entry and is never parsed as a key.
            yield return new Line(text, ending, continuing);
            continuing = EndsWithContinuation(text);
            start = end < 0 ? content.Length : end + 1;
        }
    }

    private static bool EndsWithContinuation(string text)
    {
        var backslashes = 0;
        for (var index = text.Length - 1; index >= 0 && text[index] == '\\'; index--)
        {
            backslashes++;
        }

        return backslashes % 2 == 1;
    }

    private static Entry? Parse(Line line)
    {
        if (line.Continues)
        {
            return null;
        }

        var text = line.Text;
        var index = 0;
        while (index < text.Length && text[index] is ' ' or '\t' or '\f')
        {
            index++;
        }

        if (index == text.Length || text[index] is '#' or '!')
        {
            return null;
        }

        var key = new StringBuilder();
        for (; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\\' && index + 1 < text.Length)
            {
                key.Append(character).Append(text[++index]);
                continue;
            }

            if (character is '=' or ':' or ' ' or '\t' or '\f')
            {
                break;
            }

            key.Append(character);
        }

        var separatorStart = index;
        while (index < text.Length && text[index] is ' ' or '\t' or '\f')
        {
            index++;
        }

        if (index < text.Length && text[index] is '=' or ':')
        {
            index++;
            while (index < text.Length && text[index] is ' ' or '\t' or '\f')
            {
                index++;
            }
        }

        var keyText = Unescape(key.ToString());
        var separator = text[separatorStart..index];
        return new Entry(keyText, separator, separatorStart, text[index..]);
    }

    private static string Unescape(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character != '\\' || index + 1 >= value.Length)
            {
                builder.Append(character);
                continue;
            }

            var next = value[++index];
            switch (next)
            {
                case 't': builder.Append('\t'); break;
                case 'n': builder.Append('\n'); break;
                case 'r': builder.Append('\r'); break;
                case 'f': builder.Append('\f'); break;
                case 'u' when index + 4 < value.Length &&
                              int.TryParse(value.AsSpan(index + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code):
                    builder.Append((char)code);
                    index += 4;
                    break;
                default: builder.Append(next); break;
            }
        }

        return builder.ToString();
    }

    // Escapes like java.util.Properties.store, with every non-ASCII character
    // as \uXXXX so readers that assume ISO-8859-1 or UTF-8 agree.
    private static string Escape(string value, bool isKey)
    {
        var builder = new StringBuilder(value.Length + 8);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            switch (character)
            {
                case '\\': builder.Append("\\\\"); break;
                case '\t': builder.Append("\\t"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\f': builder.Append("\\f"); break;
                case ' ' when isKey || index == 0: builder.Append("\\ "); break;
                case '=' or ':' or '#' or '!': builder.Append('\\').Append(character); break;
                default:
                    if (character is < ' ' or > '~')
                    {
                        builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        return builder.ToString();
    }
}
