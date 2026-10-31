using System.Globalization;
using System.Text;
using PlayVia.Application.Dtos.Adapters;
using PlayVia.Application.Dtos.Servers;
using PlayVia.Application.Interfaces;

namespace PlayVia.Application.Services;

public sealed record ServerFileListing(string PhysicalPath, IReadOnlyList<ServerFileEntryDto> Entries, bool Truncated);

// What the container reports about one entry; Path is relative to the root's
// physical location, after following directory symbolic links.
public sealed record ServerFileStat(ServerFileType Type, string PhysicalPath, long? SizeBytes);

// The fixed POSIX sh script of the file manager and parsers of its output.
// It runs inside the server's container (or a temporary container with the
// same volumes) as the unprivileged file user, through `sh -c` with every
// value passed as a positional argument, never interpolated into code.
//
// Arguments: <operation> <root> <protected> <operands...>. The root is the
// volume's mount path; operands are root-relative directories and single
// names validated by ServerFilePathPolicy. Every directory is resolved to its
// physical location (cd -P, pwd -P) and must stay inside the physical root,
// so symbolic links cannot lead outside the storage; final components that
// are symbolic links are never followed for reads or writes. Protected
// root-relative paths are matched after resolution. Works with GNU tools and
// BusyBox (stat fallback when find has no -printf).
public static class ServerFileScript
{
    public const string ProgramName = "playvia-files";

    public const string Script =
        """
        set -u
        op=$1; root=$2; protected=$3; shift 3
        fail() { printf 'playvia:%s\n' "$1" >&2; exit "$2"; }
        real_root=$(cd -P "$root" 2>/dev/null && pwd -P) || fail root_missing 3
        inside() { case "$1" in "$real_root"|"$real_root"/*) return 0 ;; esac; return 1; }
        relative() { r=${1#"$real_root"}; r=${r#/}; printf '%s' "$r"; }
        is_protected() { case "$protected" in *"
        $1
        "*) return 0 ;; esac; return 1; }
        directory() {
          if [ ! -d "$1" ]; then
            if [ -e "$1" ] || [ -L "$1" ]; then fail not_a_directory 8; fi
            fail not_found 4
          fi
          d=$(cd -P "$1" 2>/dev/null && pwd -P) || fail permission_denied 12
          inside "$d" || fail outside 5
          printf '%s' "$d"
        }
        exists() { [ -e "$1" ] || [ -L "$1" ]; }
        describe() {
          if [ -L "$1" ]; then printf 'link\t%s\n' "$(relative "$1")"
          elif [ -d "$1" ]; then printf 'directory\t%s\n' "$(relative "$1")"
          elif [ -f "$1" ]; then printf 'file\t%s\t' "$(relative "$1")"; wc -c < "$1"
          else printf 'other\t%s\n' "$(relative "$1")"; fi
        }
        case "$op" in
          list)
            d=$(directory "$real_root/$1") || exit $?
            [ -r "$d" ] && [ -x "$d" ] || fail permission_denied 12
            printf 'path\t%s\n' "$(relative "$d")"
            if find "$d" -maxdepth 0 -printf '' >/dev/null 2>&1; then
              printf 'format\tgnu\n'
              find "$d" -mindepth 1 -maxdepth 1 -printf '%y\t%Y\t%s\t%T@\t%f\0' 2>/dev/null | head -c "$2"
            else
              printf 'format\tstat\n'
              find "$d" -mindepth 1 -maxdepth 1 -exec stat -c '%F|%s|%Y|%n' {} + 2>/dev/null | head -c "$2"
            fi
            ;;
          stat)
            d=$(directory "$real_root/$1") || exit $?
            t="$d/$2"
            is_protected "$(relative "$t")" && fail protected 6
            exists "$t" || fail not_found 4
            describe "$t"
            ;;
          read)
            d=$(directory "$real_root/$1") || exit $?
            t="$d/$2"
            is_protected "$(relative "$t")" && fail protected 6
            [ -L "$t" ] && fail symlink 9
            exists "$t" || fail not_found 4
            [ -f "$t" ] || fail not_a_file 9
            exec cat "$t"
            ;;
          write)
            d=$(directory "$real_root/$1") || exit $?
            t="$d/$2"
            is_protected "$(relative "$t")" && fail protected 6
            [ -L "$t" ] && fail symlink 9
            [ -d "$t" ] && fail is_directory 8
            if [ -e "$t" ] && [ "$3" != 1 ]; then fail exists 7; fi
            tmp="$d/.playvia-upload-$$"
            if ! cat > "$tmp"; then rm -f "$tmp"; fail write_failed 1; fi
            if ! mv -f "$tmp" "$t"; then rm -f "$tmp"; fail write_failed 1; fi
            describe "$t"
            ;;
          mkdir)
            d=$(directory "$real_root/$1") || exit $?
            t="$d/$2"
            is_protected "$(relative "$t")" && fail protected 6
            exists "$t" && fail exists 7
            mkdir "$t" || fail mkdir_failed 1
            describe "$t"
            ;;
          move)
            from=$(directory "$real_root/$1") || exit $?
            to=$(directory "$real_root/$3") || exit $?
            s="$from/$2"; t="$to/$4"
            is_protected "$(relative "$s")" && fail protected 6
            is_protected "$(relative "$t")" && fail protected 6
            exists "$s" || fail not_found 4
            exists "$t" && fail exists 7
            if [ -d "$s" ] && [ ! -L "$s" ]; then
              case "$to/" in "$s/"*) fail into_itself 11 ;; esac
            fi
            mv "$s" "$t" || fail move_failed 1
            describe "$t"
            ;;
          delete)
            d=$(directory "$real_root/$1") || exit $?
            t="$d/$2"
            is_protected "$(relative "$t")" && fail protected 6
            exists "$t" || fail not_found 4
            rm -rf "$t" || fail delete_failed 1
            ;;
          *)
            fail unknown_operation 2
            ;;
        esac
        """;

    // A NUL-free, newline-delimited list with a leading and trailing newline,
    // so the script can match whole lines.
    public static string ProtectedList(IEnumerable<string> relativePaths) =>
        "\n" + string.Concat(relativePaths.Select(path => path + "\n"));

    public static IReadOnlyList<string> Arguments(string operation, string root, string protectedList, params string[] operands) =>
        ["/bin/sh", "-c", Script, ProgramName, operation, root, protectedList, .. operands];

    // The failure code the script reported, or null.
    // Reads a small configuration file (such as server.properties) as the
    // game's user; null when it does not exist yet (games usually create it
    // on their first start). Failures are IOExceptions with a safe message.
    public static async Task<string?> ReadSettingsFileAsync(
        IDeploymentStrategy strategy,
        ServerRuntimeReference reference,
        ServerSettingsFile file,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var result = await strategy.RunFileCommandAsync(
            reference, file.Service,
            Arguments("read", file.Directory, ProtectedList([]), string.Empty, file.FileName),
            file.FileUser, null, timeout, cancellationToken);
        if (result.ExitCode == 4 && FailureCode(result.ErrorOutput) == "not_found")
        {
            return null;
        }

        if (result.ExitCode != 0 || result.TimedOut)
        {
            throw new IOException(DescribeFailure(result.ExitCode, result.ErrorOutput));
        }

        return result.Output;
    }

    public static string? FailureCode(string errorOutput)
    {
        foreach (var line in errorOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("playvia:", StringComparison.Ordinal))
            {
                return line["playvia:".Length..];
            }
        }

        return null;
    }

    public static string DescribeFailure(int exitCode, string errorOutput) =>
        FailureCode(errorOutput) switch
        {
            "root_missing" => "This storage folder does not exist in the server's container.",
            "not_found" => "The file or folder does not exist (it may have been changed meanwhile).",
            "outside" => "The path leads outside the server's storage (for example through a symbolic link) and is not allowed.",
            "protected" => "This file holds credentials and is protected.",
            "exists" => "A file or folder with this name already exists.",
            "not_a_directory" => "The path is not a folder.",
            "is_directory" => "A folder with this name already exists.",
            "symlink" => "PlayVia does not open or overwrite symbolic links.",
            "not_a_file" => "Only regular files can be opened.",
            "into_itself" => "A folder cannot be moved into itself.",
            "permission_denied" => "The server's file user is not allowed to access this folder.",
            "write_failed" => "The file could not be written. The storage may be full or read-only.",
            "mkdir_failed" => "The folder could not be created.",
            "move_failed" => "The file or folder could not be moved.",
            "delete_failed" => "The file or folder could not be deleted completely.",
            _ when exitCode is 126 or 127 =>
                "This container image has no /bin/sh (or the tools the file manager needs), so its files cannot be managed.",
            _ => "The file operation failed in the server's container."
        };

    public static ServerFileListing ParseListing(string output, string requestedPath, int maxEntries)
    {
        var first = output.IndexOf('\n');
        var second = first < 0 ? -1 : output.IndexOf('\n', first + 1);
        if (second < 0 || !output.StartsWith("path\t", StringComparison.Ordinal))
        {
            throw new FormatException("The listing has no header.");
        }

        var physical = output[5..first];
        var format = output[(first + 1)..second];
        var body = output[(second + 1)..];
        var entries = new List<ServerFileEntryDto>();
        var truncated = false;
        if (format == "format\tgnu")
        {
            var records = body.Split('\0');
            // The last record is incomplete when the output was cut off.
            truncated = records[^1].Length > 0;
            foreach (var record in records[..^1])
            {
                var parts = record.Split('\t', 5);
                if (parts.Length == 5 && parts[0].Length == 1 && parts[1].Length == 1)
                {
                    entries.Add(Entry(
                        requestedPath, parts[4], GnuType(parts[0][0]), parts[0][0] == 'l' && parts[1][0] == 'd',
                        parts[2], parts[3]));
                }
            }
        }
        else if (format == "format\tstat")
        {
            var prefix = "/" ;
            var lines = body.Split('\n');
            truncated = lines[^1].Length > 0;
            foreach (var line in lines[..^1])
            {
                var parts = line.Split('|', 4);
                var slash = parts.Length == 4 ? parts[3].LastIndexOf('/') : -1;
                if (slash >= 0 && parts[3].StartsWith(prefix, StringComparison.Ordinal))
                {
                    entries.Add(Entry(
                        requestedPath, parts[3][(slash + 1)..], StatType(parts[0]), false, parts[1], parts[2]));
                }
            }
        }
        else
        {
            throw new FormatException("The listing format is unknown.");
        }

        var valid = entries
            .Where(entry => Domain.Validations.ServerFilePathPolicy.IsValidName(entry.Name))
            .OrderBy(entry => entry.Type is ServerFileType.Directory || entry.IsDirectoryLink ? 0 : 1)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (valid.Count > maxEntries)
        {
            valid = valid.Take(maxEntries).ToList();
            truncated = true;
        }

        return new ServerFileListing(physical, valid, truncated);
    }

    public static ServerFileStat ParseStat(string output)
    {
        var parts = output.TrimEnd('\n').Split('\t');
        var type = parts[0] switch
        {
            "file" => ServerFileType.File,
            "directory" => ServerFileType.Directory,
            "link" => ServerFileType.SymbolicLink,
            "other" => ServerFileType.Other,
            _ => throw new FormatException("The file type is unknown.")
        };
        var size = type == ServerFileType.File && parts.Length == 3 &&
                   long.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
            ? bytes
            : (long?)null;
        return new ServerFileStat(type, parts.Length > 1 ? parts[1] : string.Empty, size);
    }

    private static ServerFileEntryDto Entry(
        string directory,
        string name,
        ServerFileType type,
        bool directoryLink,
        string size,
        string modified) =>
        new(
            name,
            Domain.Validations.ServerFilePathPolicy.Combine(directory, name),
            type,
            directoryLink,
            type == ServerFileType.File &&
            long.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
                ? bytes
                : null,
            double.TryParse(modified, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000))
                : null,
            false);

    private static ServerFileType GnuType(char type) => type switch
    {
        'f' => ServerFileType.File,
        'd' => ServerFileType.Directory,
        'l' => ServerFileType.SymbolicLink,
        _ => ServerFileType.Other
    };

    private static ServerFileType StatType(string type) =>
        type.StartsWith("regular", StringComparison.Ordinal) ? ServerFileType.File
        : type == "directory" ? ServerFileType.Directory
        : type == "symbolic link" ? ServerFileType.SymbolicLink
        : ServerFileType.Other;

    // UTF-8 text without NUL bytes; null for binary or invalid content.
    public static string? DecodeText(byte[] content)
    {
        if (Array.IndexOf(content, (byte)0) >= 0)
        {
            return null;
        }

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
