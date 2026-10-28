namespace PlayVia.Application.Validations;

public sealed record GameCommandValidation(string? Command, string? Code, string? Message);

// Server-side rules for game-console commands. The command is passed to the
// game's own console as one argument (never through a shell), so these rules
// only keep it to a single printable line and route lifecycle commands to the
// operations that track them.
public static class GameCommandPolicy
{
    public const int MaxLength = 256;

    // Lifecycle changes must go through tracked operations.
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "stop", "restart", "reload", "end"
    };

    public static GameCommandValidation Validate(string? command)
    {
        var text = command?.Trim() ?? string.Empty;
        if (text.StartsWith('/'))
        {
            text = text[1..].TrimStart();
        }

        if (text.Length == 0)
        {
            return Reject("command_required", "Enter a command.");
        }

        if (text.Length > MaxLength)
        {
            return Reject("command_too_long", $"Commands may have at most {MaxLength} characters.");
        }

        if (text.Any(char.IsControl))
        {
            return Reject("command_invalid", "Commands must be a single line without control characters.");
        }

        if (!char.IsAsciiLetter(text[0]))
        {
            return Reject("command_invalid", "Commands must start with a command name.");
        }

        var name = text.Split(' ', 2)[0];
        var bare = name.Contains(':', StringComparison.Ordinal) ? name[(name.LastIndexOf(':') + 1)..] : name;
        if (Reserved.Contains(bare))
        {
            return Reject(
                "command_reserved",
                $"'{bare}' changes the server's lifecycle. Use the Stop or Restart action instead, so PlayVia can track it.");
        }

        return new GameCommandValidation(text, null, null);
    }

    private static GameCommandValidation Reject(string code, string message) => new(null, code, message);
}
